using Orb.Core;

namespace Orb.Animation;

internal static class Motion
{
    public static SpringConfig Morph { get; private set; } = new(0.42f, 0.78f);
    public static SpringConfig Content { get; private set; } = new(0.26f, 1f);
    public static SpringConfig ContentOut { get; private set; } = new(0.14f, 1f);
    public static SpringConfig Press { get; private set; } = new(0.22f, 0.6f);
    public static SpringConfig Smooth { get; private set; } = new(0.35f, 1f);
    public static bool Reduced { get; private set; }

    public static void Apply(MotionStyle style, float speed)
    {
        Reduced = style == MotionStyle.Reduced;
        var morph = style switch
        {
            MotionStyle.Gentle => new SpringConfig(0.55f, 0.92f),
            MotionStyle.Bouncy => new SpringConfig(0.46f, 0.6f),
            MotionStyle.Snappy => new SpringConfig(0.28f, 0.88f),
            MotionStyle.Reduced => new SpringConfig(0.22f, 1f),
            _ => new SpringConfig(0.42f, 0.78f),
        };
        Morph = morph.Scaled(speed);
        Content = new SpringConfig(style == MotionStyle.Bouncy ? 0.3f : 0.26f, 1f).Scaled(speed);
        ContentOut = new SpringConfig(0.14f, 1f).Scaled(speed);
        Press = new SpringConfig(0.22f, style == MotionStyle.Reduced ? 1f : 0.6f).Scaled(speed);
        Smooth = new SpringConfig(0.35f, 1f).Scaled(speed);
    }
}
