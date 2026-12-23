using System.Drawing;
using System.Globalization;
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
        IdleContent.System => "CPU, memory and GPU",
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
                if (s.Gpu is { } load)
                {
                    var gpu = (int)MathF.Round(load * 100);
                    runs[^1] = runs[^1] with { Gap = 9f };
                    runs.Add(new IdleRun("GPU", "GPU", FontWeight.Medium, Tertiary, 4f));
                    runs.Add(new IdleRun($"{gpu}%", "88%", FontWeight.SemiBold, gpu >= 95 ? AlertRed : Fg, 0f));
                }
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

    private readonly record struct IdleCell(string Text, float Size, FontWeight Weight, Color4 Color, float Gap, bool IsBattery = false, string? Template = null);

    private List<IdleCell> IdleStack()
    {
        var b = _settings.Behavior;
        var cells = IdleCells(b.IdleContent);
        if (b.IdleContentExtra == b.IdleContent) return cells;
        var extra = IdleCells(b.IdleContentExtra);
        if (cells.Count > 0 && extra.Count > 0) cells[^1] = cells[^1] with { Gap = 9f };
        cells.AddRange(extra);
        return cells;
    }

    private List<IdleCell> IdleCells(IdleContent content)
    {
        const float Small = 9.5f;
        var now = DateTime.Now;
        List<IdleCell> Meter(string label, float value, float limit)
        {
            var percent = (int)MathF.Round(value * 100);
            return [new IdleCell(label, Small, FontWeight.Medium, Tertiary, 0f), new IdleCell($"{percent}%", 12f, FontWeight.SemiBold, value >= limit ? AlertRed : Fg, 5f, Template: "88%")];
        }
        switch (content)
        {
            case IdleContent.Clock:
            {
                var parts = now.ToString("t", L.Culture).Split([' ', '\u202F', '\u00A0'], StringSplitOptions.RemoveEmptyEntries);
                return parts.Select((part, i) => new IdleCell(part, i == 0 ? 13f : Small, FontWeight.SemiBold, i == 0 ? Fg : Fg2, 0f)).ToList();
            }
            case IdleContent.Date:
                return
                [
                    new IdleCell(now.ToString("ddd", L.Culture), Small, FontWeight.Medium, Fg2, 0f),
                    new IdleCell(now.Day.ToString(CultureInfo.InvariantCulture), 14f, FontWeight.SemiBold, Fg, 0f),
                ];
            case IdleContent.NetworkSpeed when Stats is { } s:
            {
                if (!_settings.Stats.ShowZeroSpeed && s.DownBytesPerSec + s.UpBytesPerSec < 1024f) return [];
                List<IdleCell> Speed(string arrow, float value, Color4 color)
                {
                    var parts = SystemStats.FormatSpeed(value, _settings.Stats.BitsPerSecond).Split(' ');
                    return [new IdleCell($"{arrow} {parts[0]}", 11f, FontWeight.SemiBold, color, 0f, Template: $"{arrow} 88.8"), new IdleCell(parts[^1], Small, FontWeight.Medium, Tertiary, 5f, Template: "MB/s")];
                }
                return [.. Speed("\u2193", s.DownBytesPerSec, Fg), .. Speed("\u2191", s.UpBytesPerSec, Fg2)];
            }
            case IdleContent.System when Stats is { } s:
            {
                List<IdleCell> cells = [.. Meter("CPU", s.Cpu, 0.85f), .. Meter("RAM", s.Memory, 0.9f)];
                if (s.Gpu is { } load) cells.AddRange(Meter("GPU", load, 0.95f));
                return cells;
            }
            case IdleContent.Battery when BatteryInfo?.Invoke() is { HasBattery: true } b:
                return [new IdleCell("", 13f, FontWeight.Medium, Fg, 1f, IsBattery: true), new IdleCell($"{b.Percent}%", 11f, FontWeight.SemiBold, Fg, 0f)];
            case IdleContent.Volume:
                return
                [
                    new IdleCell(L.T("Vol"), Small, FontWeight.Medium, Tertiary, 0f),
                    new IdleCell(_audio.Muted ? L.T("Muted") : $"{(int)MathF.Round(_audio.Volume * 100)}%", 11f, FontWeight.SemiBold, Fg, 0f, Template: "100%"),
                ];
            case IdleContent.NextEvent when _settings.Calendar.Enabled && Calendar?.Next() is { } e:
                return
                [
                    new IdleCell(L.T("Next"), Small, FontWeight.Medium, Tertiary, 0f),
                    new IdleCell(e.Start <= now ? L.T("now") : e.AllDay || e.Start.Date != now.Date ? e.Start.ToString("ddd", L.Culture) : e.Start.ToString("H:mm", CultureInfo.InvariantCulture), 12f, FontWeight.SemiBold, Fg, 0f),
                ];
        }
        return [];
    }

    private static float IdleCellHeight(IdleCell cell) => cell.Size * 1.36f + cell.Gap;

    private SizeF IdleStackSize()
    {
        var cells = IdleStack();
        if (cells.Count == 0) return new SizeF(SideWidth * 0.8f, _settings.Appearance.IdleWidth);
        var width = cells.Max(c => MathF.Max(_kit.TextWidth(c.Text, U(c.Size), c.Weight), _kit.TextWidth(c.Template ?? "", U(c.Size), c.Weight))) / S;
        return new SizeF(MathF.Max(SideWidth, width + 18f), MathF.Max(SideWidth, cells.Sum(IdleCellHeight) - cells[^1].Gap + 28f));
    }

    private void DrawIdleStack(RectangleF r)
    {
        var cells = IdleStack();
        if (cells.Count == 0) return;
        var x = r.X + r.Width / 2f;
        var y = r.Y + (r.Height - U(cells.Sum(IdleCellHeight) - cells[^1].Gap)) / 2f;
        foreach (var cell in cells)
        {
            if (cell.IsBattery)
            {
                var (percent, charging, _) = BatteryInfo?.Invoke() ?? default;
                var fill = charging ? new Color4(0.2f, 0.84f, 0.35f, 1f) : percent < 20 ? AlertRed : Fg;
                Icons.Battery(_kit, new Vector2(x, y + U(cell.Size * 0.68f)), U(17f), Fg, fill, percent / 100f, charging);
            }
            else
            {
                _kit.Text(cell.Text, x, y, U(cell.Size), cell.Weight, cell.Color, TextAlign.Center);
            }
            y += U(IdleCellHeight(cell));
        }
    }

    private void DrawIdle(RectangleF r)
    {
        if (Side)
        {
            DrawIdleStack(r);
            return;
        }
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
