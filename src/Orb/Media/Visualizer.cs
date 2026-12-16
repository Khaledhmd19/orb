using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace Orb.Media;

internal sealed class Visualizer : IDisposable
{
    private const int FftSize = 1024;
    private const int FftLog = 10;
    private const int MaxBands = 32;

    private readonly float[] _ring = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly float[] _raw = new float[MaxBands];
    private readonly float[] _shown = new float[MaxBands];
    private readonly object _gate = new();
    private WasapiRecorder? _capture;
    private int _ringPos;
    private int _bandCount = 5;
    private long _lastDataTicks;

    public float Sensitivity { get; set; } = 1f;

    public bool IsRunning => _capture is not null;

    public int BandCount
    {
        get => _bandCount;
        set => _bandCount = Math.Clamp(value, 3, MaxBands);
    }

    public bool HasSignal => Environment.TickCount64 - Interlocked.Read(ref _lastDataTicks) < 400;

    public void Start()
    {
        if (_capture is not null) return;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device)) return;
            _capture = new WasapiRecorderBuilder().WithDevice(device).WithLoopbackCapture().WithSharedMode().Build();
            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null) Log.Error("visualizer.stopped", e.Exception);
            };
            _capture.StartRecording();
        }
        catch (Exception ex)
        {
            Log.Error("visualizer.start", ex);
            _capture?.Dispose();
            _capture = null;
        }
    }

    public void Stop()
    {
        if (_capture is null) return;
        try
        {
            _capture.DataAvailable -= OnData;
            _capture.StopRecording();
            _capture.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("visualizer.stop", ex);
        }
        _capture = null;
        lock (_gate) Array.Clear(_raw);
    }

    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long position, long qpc)
    {
        var capture = _capture;
        if (capture is null || buffer.Length == 0) return;
        var format = capture.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.IeeeFloat && format.BitsPerSample != 32) return;
        var channels = Math.Max(1, format.Channels);
        var frames = buffer.Length / 4 / channels;
        var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer);
        if ((flags & AudioClientBufferFlags.Silent) != 0) span = [];
        if (span.Length < frames * channels) frames = span.Length / channels;
        for (var f = 0; f < frames; f++)
        {
            float sum = 0;
            for (var c = 0; c < channels; c++) sum += span[f * channels + c];
            _ring[_ringPos] = sum / channels;
            _ringPos = (_ringPos + 1) % FftSize;
        }
        Interlocked.Exchange(ref _lastDataTicks, Environment.TickCount64);
        Analyze(format.SampleRate);
    }

    private void Analyze(int sampleRate)
    {
        for (var i = 0; i < FftSize; i++)
        {
            var s = _ring[(_ringPos + i) % FftSize];
            _fft[i].X = (float)(s * FastFourierTransform.HannWindow(i, FftSize));
            _fft[i].Y = 0;
        }
        FastFourierTransform.FFT(true, FftLog, _fft);

        var bands = _bandCount;
        var minF = 60.0;
        var maxF = Math.Min(14000.0, sampleRate / 2.0);
        var binHz = sampleRate / (double)FftSize;
        Span<float> values = stackalloc float[MaxBands];
        for (var b = 0; b < bands; b++)
        {
            var f0 = minF * Math.Pow(maxF / minF, b / (double)bands);
            var f1 = minF * Math.Pow(maxF / minF, (b + 1) / (double)bands);
            var i0 = Math.Max(1, (int)(f0 / binHz));
            var i1 = Math.Max(i0 + 1, (int)(f1 / binHz));
            double peak = 0;
            for (var i = i0; i < i1 && i < FftSize / 2; i++)
            {
                var m = Math.Sqrt(_fft[i].X * _fft[i].X + _fft[i].Y * _fft[i].Y);
                if (m > peak) peak = m;
            }
            var tilt = 1.0 + b / (double)bands * 1.6;
            var db = 20 * Math.Log10(peak * tilt + 1e-9);
            values[b] = (float)Math.Clamp((db + 62) / 52.0 * Sensitivity, 0, 1);
        }
        lock (_gate)
        {
            for (var b = 0; b < bands; b++) _raw[b] = values[b];
        }
    }

    public ReadOnlySpan<float> Sample(float dt, bool playing)
    {
        var bands = _bandCount;
        var signal = playing && HasSignal;
        lock (_gate)
        {
            for (var b = 0; b < bands; b++)
            {
                var target = signal ? _raw[b] : 0f;
                var rate = target > _shown[b] ? 28f : 9f;
                _shown[b] += (target - _shown[b]) * (1f - MathF.Exp(-rate * dt));
            }
        }
        return _shown.AsSpan(0, bands);
    }

    public bool IsAnimating
    {
        get
        {
            for (var b = 0; b < _bandCount; b++)
            {
                if (_shown[b] > 0.004f) return true;
            }
            return false;
        }
    }

    public void Dispose() => Stop();
}
