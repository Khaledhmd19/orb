using System.Drawing;
using System.Numerics;
using Orb.Core;
using Orb.Rendering;
using Orb.Services;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private const float IdleFont = 11.5f;
    private const float IdleEventWidth = 190f;

    private readonly record struct IdleRun(string Text, string Template, FontWeight Weight, Color4 Color, float Gap, bool IsBattery = false);

    public static string IdleName(IdleContent content) => L.T(content switch
    {
        IdleContent.Clock => "Clock",
        IdleContent.Date => "Date",
        IdleContent.NetworkSpeed => "Internet speed",
        IdleContent.System => "CPU and memory",
        IdleContent.Battery => "Battery",
        IdleContent.Volume => "Volume",
        IdleContent.NextEvent => "Next meeting",
        _ => "Nothing",
    });

    private bool IdleShows(IdleContent content) => _settings.Behavior.IdleContent == content || _settings.Behavior.IdleContentExtra == content;

    private List<IdleRun> IdleRuns(IdleContent content)
    {
        var runs = new List<IdleRun>();
        var now = DateTime.Now;
        switch (content)
        {
            case IdleContent.Clock:
            {
                var text = now.ToString("t", L.Culture);
                runs.Add(new IdleRun(text, text, FontWeight.SemiBold, Fg, 0f));
                break;
            }
            case IdleContent.Date:
            {
                var text = now.ToString(L.T("ddd, MMM d"), L.Culture);
                runs.Add(new IdleRun(text, text, FontWeight.Medium, Fg2, 0f));
                break;
            }
            case IdleContent.NetworkSpeed when Stats is { } s:
            {
                if (!_settings.Stats.ShowZeroSpeed && s.DownBytesPerSec + s.UpBytesPerSec < 1024f) break;
                var bits = _settings.Stats.BitsPerSecond;
                var template = bits ? "88.8 Mb/s" : "88.8 MB/s";
                runs.Add(new IdleRun("\u2193", "\u2193", FontWeight.SemiBold, Accent, 4f));
                runs.Add(new IdleRun(SystemStats.FormatSpeed(s.DownBytesPerSec, bits), template, FontWeight.Medium, Fg, 8f));
                runs.Add(new IdleRun("\u2191", "\u2191", FontWeight.SemiBold, Fg2, 4f));
                runs.Add(new IdleRun(SystemStats.FormatSpeed(s.UpBytesPerSec, bits), template, FontWeight.Medium, Fg2, 0f));
                break;
            }
            case IdleContent.System when Stats is { } s:
            {
                var cpu = (int)MathF.Round(s.Cpu * 100);
                var memory = (int)MathF.Round(s.Memory * 100);
                runs.Add(new IdleRun("CPU", "CPU", FontWeight.Medium, Tertiary, 4f));
                runs.Add(new IdleRun($"{cpu}%", "88%", FontWeight.SemiBold, cpu >= 85 ? AlertRed : Fg, 9f));
                runs.Add(new IdleRun("RAM", "RAM", FontWeight.Medium, Tertiary, 4f));
                runs.Add(new IdleRun($"{memory}%", "88%", FontWeight.SemiBold, memory >= 90 ? AlertRed : Fg, 0f));
                break;
            }
            case IdleContent.Battery when BatteryInfo?.Invoke() is { HasBattery: true } b:
                runs.Add(new IdleRun("", "", FontWeight.Medium, Fg, 5f, IsBattery: true));
                runs.Add(new IdleRun($"{b.Percent}%", $"{b.Percent}%", FontWeight.SemiBold, Fg, 0f));
                break;
            case IdleContent.Volume:
            {
                var text = _audio.Muted ? L.T("Muted") : $"{(int)MathF.Round(_audio.Volume * 100)}%";
                runs.Add(new IdleRun(L.T("Vol"), L.T("Vol"), FontWeight.Medium, Tertiary, 4f));
                runs.Add(new IdleRun(text, text, FontWeight.SemiBold, Fg, 0f));
                break;
            }
            case IdleContent.NextEvent when NextEventText(always: true) is { Length: > 0 } text:
                runs.Add(new IdleRun(text, text, FontWeight.Medium, Fg, 0f));
                break;
        }
        return runs;
    }

    private static readonly Color4 AlertRed = new(1f, 0.37f, 0.34f, 1f);

    private List<IdleRun> IdleLine()
    {
        var b = _settings.Behavior;
        var line = IdleRuns(b.IdleContent);
        if (b.IdleContentExtra == b.IdleContent) return line;
        var extra = IdleRuns(b.IdleContentExtra);
        if (line.Count > 0 && extra.Count > 0)
        {
            line[^1] = line[^1] with { Gap = 8f };
            line.Add(new IdleRun("\u00B7", "\u00B7", FontWeight.Bold, Tertiary, 8f));
        }
        line.AddRange(extra);
        return line;
    }

    private float IdleRunWidth(IdleRun run)
    {
        if (run.IsBattery) return U(24f);
        var size = U(IdleFont);
        return MathF.Min(U(IdleEventWidth), MathF.Max(_kit.TextWidth(run.Template, size, run.Weight), _kit.TextWidth(run.Text, size, run.Weight)));
    }

    private float IdleLineWidth(List<IdleRun> line) => line.Sum(run => IdleRunWidth(run) + U(run.Gap));

    private float IdleWidth()
    {
        var line = IdleLine();
        return line.Count == 0 ? _settings.Appearance.IdleWidth : MathF.Max(_settings.Appearance.IdleWidth, IdleLineWidth(line) / S + 32f);
    }

    private void DrawIdle(RectangleF r)
    {
        var line = IdleLine();
        if (line.Count == 0) return;
        var size = U(IdleFont);
        var x = r.X + (r.Width - IdleLineWidth(line)) / 2f;
        foreach (var run in line)
        {
            var width = IdleRunWidth(run);
            if (run.IsBattery)
            {
                var (percent, charging, _) = BatteryInfo?.Invoke() ?? default;
                var fill = charging ? new Color4(0.2f, 0.84f, 0.35f, 1f) : percent < 20 ? AlertRed : Fg;
                Icons.Battery(_kit, new Vector2(x + width / 2f, r.Y + r.Height / 2f), U(17f), Fg, fill, percent / 100f, charging);
            }
            else
            {
                _kit.TextClipped(run.Text, new RectangleF(x, r.Y, width, r.Height), size, run.Weight, run.Color, 0f, U(10f));
            }
            x += width + U(run.Gap);
        }
    }
}
