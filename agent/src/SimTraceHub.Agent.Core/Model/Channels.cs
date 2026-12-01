namespace SimTraceHub.Agent.Core.Model;

/// <summary>
/// Extra channels, with the same name and unit in every game. A value the game does not fill (out of its plausible range)
/// is left out instead of being sent as if it were a reading. Only what the game reports: nothing is computed here.
/// </summary>
public sealed class Channels
{
    private static readonly string[] Wheels = ["FL", "FR", "RL", "RR"];
    private static readonly string[] Slow = ["brakeTemp", "tyrePress", "tyreWear", "fuel"];

    private readonly Dictionary<string, double> _values = [];

    /// <summary>Channels that change slowly: sent a few times per second, to keep laps small.</summary>
    public static bool IsSlow(string name) => Slow.Any(s => name.StartsWith(s, StringComparison.Ordinal));

    public Dictionary<string, double> Values => _values;

    public Channels Add(string name, double? value, int decimals, double min, double max)
    {
        if (value is { } v && double.IsFinite(v) && v >= min && v <= max) _values[name] = Math.Round(v, decimals);
        return this;
    }

    /// <summary>Accelerations in g, as the game reports them (the sign convention differs: the site settles it).</summary>
    public Channels G(double? lateral, double? longitudinal) => Add("gLat", lateral, 2, -15, 15).Add("gLong", longitudinal, 2, -15, 15);

    /// <summary>Rotation of the car around the vertical axis (rad/s).</summary>
    public Channels Yaw(double? radiansPerSecond) => Add("yaw", radiansPerSecond, 3, -20, 20);

    /// <summary>Intervention of the aid right now, 0..1.</summary>
    public Channels Abs(double? v) => Add("abs", v, 2, 0, 1);
    public Channels Tc(double? v) => Add("tc", v, 2, 0, 1);

    /// <summary>Litres (kilograms in F1, under "fuelKg").</summary>
    public Channels Fuel(double? litres) => Add("fuel", litres, 2, 0, 1000);

    /// <summary>Rotation speed of each wheel, in the unit of the game (rad/s, or m/s in F1). FL, FR, RL, RR.</summary>
    public Channels WheelSpeed(Func<int, double> wheel) => Four("wheel", i => Math.Abs(wheel(i)), 1, 0, 2000);

    /// <summary>°C.</summary>
    public Channels BrakeTemp(Func<int, double> wheel) => Four("brakeTemp", wheel, 0, 1, 2000);

    /// <summary>psi.</summary>
    public Channels TyrePressure(Func<int, double> wheel) => Four("tyrePress", wheel, 1, 1, 120);

    /// <summary>% worn: 0 is a new tyre.</summary>
    public Channels TyreWear(Func<int, double> wheel) => Four("tyreWear", wheel, 1, 0, 100);

    private Channels Four(string name, Func<int, double> wheel, int decimals, double min, double max)
    {
        // The four wheels or none: a half-filled set would be read as a difference between them.
        var v = new double[4];
        for (var i = 0; i < 4; i++)
        {
            v[i] = wheel(i);
            if (!double.IsFinite(v[i]) || v[i] < min || v[i] > max) return this;
        }
        for (var i = 0; i < 4; i++) _values[name + Wheels[i]] = Math.Round(v[i], decimals);
        return this;
    }

    public const double Gravity = 9.80665;
    public const double PsiPerKpa = 0.1450377;
}
