using Orb.Core;

namespace Orb.Animation;

internal sealed record MotionSet(SpringConfig Morph, SpringConfig Content, SpringConfig ContentOut, SpringConfig Smooth, float Speed);

internal static class Motion
{
    public static MotionSet Open { get; private set; } = Build(MotionStyle.Apple, 1f);
    public static MotionSet Close { get; private set; } = Build(MotionStyle.Apple, 1f);
    public static SpringConfig Press { get; private set; } = new(0.22f, 0.6f);
    public static bool Reduced { get; private set; }

    public static void Apply(MotionStyle style, float openSpeed, float closeSpeed)
    {
        Reduced = style == MotionStyle.Reduced;
        Open = Build(style, openSpeed);
        Close = Build(style, closeSpeed);
        Press = new SpringConfig(0.22f, style == MotionStyle.Reduced ? 1f : 0.6f);
    }

    private static MotionSet Build(MotionStyle style, float speed)
    {
        speed = Math.Clamp(speed, 0.25f, 3f);
        var morph = style switch
        {
            MotionStyle.Gentle => new SpringConfig(0.55f, 0.92f),
            MotionStyle.Bouncy => new SpringConfig(0.46f, 0.6f),
            MotionStyle.Snappy => new SpringConfig(0.28f, 0.88f),
            MotionStyle.Reduced => new SpringConfig(0.22f, 1f),
            _ => new SpringConfig(0.42f, 0.78f),
        };
        return new MotionSet(
            morph.Scaled(speed),
            new SpringConfig(style == MotionStyle.Bouncy ? 0.3f : 0.26f, 1f).Scaled(speed),
            new SpringConfig(0.14f, 1f).Scaled(speed),
            new SpringConfig(0.35f, 1f).Scaled(speed),
            speed);
    }
}
