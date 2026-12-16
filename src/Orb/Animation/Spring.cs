namespace Orb.Animation;

internal struct SpringConfig(float response, float damping)
{
    public float Response = response;
    public float Damping = damping;

    public readonly SpringConfig Scaled(float speed) => new(Response / MathF.Max(speed, 0.1f), Damping);
}

internal sealed class Spring(float value, SpringConfig config)
{
    private const float Step = 1f / 240f;

    public float Value { get; private set; } = value;
    public float Velocity { get; private set; }
    public float Target { get; private set; } = value;
    public SpringConfig Config { get; set; } = config;
    public float Epsilon { get; set; } = 0.01f;

    public bool IsSettled => MathF.Abs(Value - Target) < Epsilon && MathF.Abs(Velocity) < Epsilon * 4f;

    public void SetTarget(float target) => Target = target;

    public void SetTarget(float target, SpringConfig config)
    {
        Target = target;
        Config = config;
    }

    public void Snap(float value)
    {
        Value = value;
        Target = value;
        Velocity = 0;
    }

    public void Impulse(float velocity) => Velocity += velocity;

    public void Update(float dt)
    {
        if (IsSettled)
        {
            Value = Target;
            Velocity = 0;
            return;
        }

        var response = MathF.Max(Config.Response, 0.02f);
        var omega = 2f * MathF.PI / response;
        var stiffness = omega * omega;
        var damping = 2f * Config.Damping * omega;
        dt = MathF.Min(dt, 0.1f);
        while (dt > 0)
        {
            var h = MathF.Min(dt, Step);
            var force = -stiffness * (Value - Target) - damping * Velocity;
            Velocity += force * h;
            Value += Velocity * h;
            dt -= h;
        }
    }
}
