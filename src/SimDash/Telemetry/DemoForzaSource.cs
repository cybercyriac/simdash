using SimDash.Input;

namespace SimDash.Telemetry;

/// <summary>
/// Demo de Forza (<c>simdash --demo-forza</c>): el mismo coche de juguete que <see cref="DemoSource"/>, pero cada
/// fotograma se escribe como un paquete «Data Out» de Forza Horizon (324 bytes) y se vuelve a leer con
/// <see cref="ForzaPacketReader"/>. Así el móvil ve exactamente lo que vería con el juego: sin testigos de luces
/// ni presiones, gasolina en %, RPM máximas del paquete…
/// </summary>
public sealed class DemoForzaSource(DemoSource demo) : ITelemetrySource
{
    /// <summary>Ordinal inventado por coche de la demo (no son los de Forza: no hay tabla de coches).</summary>
    public const int FirstOrdinal = 9000;

    private RawFrame _ac;
    private readonly uint _start = (uint)Environment.TickCount;

    public bool TryRead(ref RawFrame frame)
    {
        if (!demo.TryRead(ref _ac)) return false;
        var bytes = ForzaPacketReader.Write(ToForza(in _ac), ForzaLayout.Horizon);
        if (!ForzaPacketReader.TryRead(bytes, out var p)) return false;
        frame.Game = Game.Forza;
        frame.Forza = p;
        frame.CspAlive = false;
        return true;
    }

    private ForzaPacket ToForza(in RawFrame f)
    {
        ref readonly var ph = ref f.Physics;
        ref readonly var g = ref f.Graphics;
        ref readonly var s = ref f.Static;
        string car = AcText.Read(s.CarModel);
        int index = Math.Max(0, Array.FindIndex(DemoSource.Cars, c => c.Id == car));
        float v = ph.SpeedKmh / 3.6f;
        var p = new ForzaPacket
        {
            IsRaceOn = 1,
            TimestampMs = (uint)Environment.TickCount - _start,
            EngineMaxRpm = s.MaxRpm,
            EngineIdleRpm = DemoSource.Cars[index].IdleRpm,
            CurrentEngineRpm = ph.Rpms,
            AccelerationX = ph.AccG[0] * 9.81f,
            AccelerationY = 0,
            AccelerationZ = ph.AccG[2] * 9.81f,
            VelocityZ = v,
            CarOrdinal = FirstOrdinal + index,
            CarClass = 3 + index % 3, // A, S1, S2
            CarPerformanceIndex = 780 + 50 * (index % 3),
            DrivetrainType = index is 1 ? 0 : index is 3 or 4 ? 2 : 1,
            NumCylinders = index is 2 ? 6 : index is 3 ? 5 : index is 0 ? 6 : 4,
            Speed = v,
            Boost = ph.TurboBoost * 14.5038f,
            Fuel = s.MaxFuel > 0 ? ph.Fuel / s.MaxFuel : 0,
            BestLap = g.IBestTime / 1000f,
            LastLap = g.ILastTime / 1000f,
            CurrentLap = g.ICurrentTime / 1000f,
            LapNumber = g.CompletedLaps,
            RacePosition = g.Position,
            Accel = (byte)Math.Round(Math.Clamp(ph.Gas, 0, 1) * 255),
            Brake = (byte)Math.Round(Math.Clamp(ph.Brake, 0, 1) * 255),
            Clutch = (byte)Math.Round(Math.Clamp(ph.Clutch, 0, 1) * 255),
            HandBrake = 0,
            Gear = ph.Gear switch { 0 => 0, 1 => 11, var n => (byte)(n - 1) }, // AC 0 R, 1 N, 2 primera → Forza 0 R, 11 N
        };
        // °C → °F, como los manda Forza.
        for (int w = 0; w < 4; w++) p.TireTemp[w] = ph.TyreCoreTemperature[w] * 9 / 5f + 32;

        // Lo que la demo de AC no inventa y Forza sí manda: deslizamiento, suspensión, potencia, par y dirección.
        // Valores de juguete sacados de las G y los pedales, en los mismos rangos que una captura real de FH6.
        float lat = ph.AccG[0], lon = ph.AccG[2], gas = Math.Clamp(ph.Gas, 0, 1), brake = Math.Clamp(ph.Brake, 0, 1);
        bool rearDriven = p.DrivetrainType != 0, frontDriven = p.DrivetrainType != 1;
        for (int w = 0; w < 4; w++)
        {
            bool front = w < 2, left = w % 2 == 0;
            float load = 1 + (left ? -lat : lat) * 0.35f + (front ? -lon : lon) * 0.25f;
            float drive = (front ? frontDriven : rearDriven) ? gas * 0.35f : 0;
            float slip = 0.04f + MathF.Abs(lat) * 0.45f / Math.Max(0.4f, load) + drive + (front ? brake * 0.5f : brake * 0.3f);
            p.TireCombinedSlip[w] = slip;
            p.TireSlipRatio[w] = drive + brake * 0.4f;
            p.TireSlipAngle[w] = lat * 0.4f;
            p.SuspensionTravel[w] = Math.Clamp(0.5f + (load - 1) * 0.6f, 0, 1);
            p.SuspensionTravelMeters[w] = (p.SuspensionTravel[w] - 0.5f) * 0.2f;
        }
        float peakNm = 380 + 140 * index, rpmFrac = s.MaxRpm > 0 ? ph.Rpms / s.MaxRpm : 0;
        p.Torque = gas > 0.02f ? peakNm * gas * (0.75f + 0.5f * rpmFrac - 0.35f * rpmFrac * rpmFrac) : -40;
        p.Power = p.Torque * ph.Rpms * MathF.Tau / 60;
        p.Steer = (sbyte)Math.Clamp(MathF.Round(-lat * 90), -127, 127);
        return p;
    }

    public void OnAction(string id, ActionPhase phase) => demo.OnAction(id, phase);

    public void Dispose() => demo.Dispose();
}
