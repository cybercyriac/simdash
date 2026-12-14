using System.Buffers.Binary;

namespace SimDash.Telemetry;

// «Data Out» de Forza: el juego manda por UDP un paquete por fotograma (little-endian, sin cabecera ni versión).
// Fuentes del formato:
//   · Forza Horizon 6 «Data Out» Documentation (Turn 10/Playground, oficial, mayo de 2026):
//     https://support.forza.net/hc/en-us/articles/51744149102611
//     324 bytes fijos. Tras NumCylinders (byte 232) mete 12 bytes propios de Horizon (CarGroup, SmashableVelDiff,
//     SmashableMass) y luego el bloque «Dash» de Motorsport; no trae TireWear ni TrackOrdinal.
//   · Forza Motorsport «Data Out» Documentation (oficial, 2023): formatos «Sled» (232 bytes) y «Dash»; en FM7 el
//     Dash mide 311 bytes y en Forza Motorsport (2023) 331 (añade TireWear ×4 y TrackOrdinal al final).
//     https://support.forza.net/hc/en-us/articles/21742934024211
//   · geeooff/forza-data-web (Apache-2.0), lector en C#: FH4/FH5 = 324 bytes con los 12 bytes extra en 232..244,
//     Gear 0 = marcha atrás y 11 = punto muerto, y las clases de Horizon D, C, B, A, S1, S2, X.
//     https://github.com/geeooff/forza-data-web
//   · Hilo del foro oficial sobre el paquete de FH4/FH5 (los 12 bytes extra y un FH5 que mandaba 323 bytes):
//     https://forums.forza.net/t/data-out-telemetry-variables-and-structure/535984
//
// Comprobado con capturas reales de FH6 (324 bytes, ver tests/SimDash.Tests/Fixtures). El formato se elige por la longitud,
// se aceptan las variantes conocidas y, si llega otra longitud, se lee lo que cuadre y se avisa una vez en la consola.

/// <summary>Cómo viene organizado el paquete.</summary>
public enum ForzaLayout
{
    /// <summary>Solo «Sled» (232 bytes): motor, aceleraciones, ruedas y coche; sin marcha, pedales, vueltas ni gasolina.</summary>
    Sled,
    /// <summary>Forza Motorsport 7 «Dash» (311 bytes): Sled + Dash seguido.</summary>
    MotorsportDash,
    /// <summary>Forza Horizon 4/5/6 (324 bytes): Sled + 12 bytes de Horizon + Dash.</summary>
    Horizon,
    /// <summary>Forza Motorsport (2023) «Dash» (331 bytes): Sled + Dash + desgaste de neumáticos + pista.</summary>
    Motorsport2023,
}

/// <summary>
/// Un paquete de Data Out ya leído, con todos los campos del formato.
/// Ruedas: 0 delantera izquierda, 1 delantera derecha, 2 trasera izquierda, 3 trasera derecha.
/// </summary>
public struct ForzaPacket
{
    public ForzaLayout Layout;
    /// <summary>Bytes que llegaron.</summary>
    public int Length;
    /// <summary>La longitud no es ninguna de las conocidas: el formato se ha deducido.</summary>
    public bool Guessed;

    // ---- Sled (todos los formatos)
    /// <summary>1 conduciendo; 0 en menús o con la carrera parada.</summary>
    public int IsRaceOn;
    public uint TimestampMs;
    public float EngineMaxRpm, EngineIdleRpm, CurrentEngineRpm;
    /// <summary>m/s² en ejes del coche: X derecha, Y arriba, Z adelante.</summary>
    public float AccelerationX, AccelerationY, AccelerationZ;
    /// <summary>m/s en ejes del coche.</summary>
    public float VelocityX, VelocityY, VelocityZ;
    /// <summary>rad/s en ejes del coche (X cabeceo, Y guiñada, Z balanceo).</summary>
    public float AngularVelocityX, AngularVelocityY, AngularVelocityZ;
    /// <summary>Orientación del coche en radianes.</summary>
    public float Yaw, Pitch, Roll;
    /// <summary>Recorrido de suspensión normalizado: 0 extendida del todo, 1 comprimida a tope.</summary>
    public Float4 SuspensionTravel;
    /// <summary>Deslizamiento longitudinal normalizado: 0 agarre total, más de 1 sin agarre.</summary>
    public Float4 TireSlipRatio;
    /// <summary>Giro de cada rueda en rad/s.</summary>
    public Float4 WheelRotationSpeed;
    /// <summary>1 si la rueda pisa un piano.</summary>
    public Float4 WheelOnRumbleStrip;
    /// <summary>Profundidad del charco bajo la rueda, 0–1.</summary>
    public Float4 WheelInPuddleDepth;
    /// <summary>Vibración de la superficie para el force feedback.</summary>
    public Float4 SurfaceRumble;
    /// <summary>Ángulo de deriva normalizado: 0 agarre total, más de 1 sin agarre.</summary>
    public Float4 TireSlipAngle;
    /// <summary>Deslizamiento combinado (longitudinal + lateral) normalizado: 0 agarre total, más de 1 sin agarre.</summary>
    public Float4 TireCombinedSlip;
    /// <summary>Recorrido de suspensión en metros.</summary>
    public Float4 SuspensionTravelMeters;
    public int CarOrdinal, CarClass, CarPerformanceIndex, DrivetrainType, NumCylinders;

    // ---- Solo Horizon (12 bytes entre el Sled y el Dash)
    public int CarGroup;
    public float SmashableVelDiff, SmashableMass;

    // ---- Dash (todos menos Sled)
    public bool HasDash;
    /// <summary>Posición en el mundo, en metros.</summary>
    public float PositionX, PositionY, PositionZ;
    /// <summary>m/s.</summary>
    public float Speed;
    /// <summary>W y N·m.</summary>
    public float Power, Torque;
    /// <summary>Temperatura de los neumáticos tal cual la da el juego (°F según la comunidad; la doc no dice la unidad).</summary>
    public Float4 TireTemp;
    /// <summary>psi sobre la atmosférica.</summary>
    public float Boost;
    /// <summary>0 vacío … 1 lleno.</summary>
    public float Fuel;
    public float DistanceTraveled;
    /// <summary>Segundos; 0 si no aplica.</summary>
    public float BestLap, LastLap, CurrentLap, CurrentRaceTime;
    public int LapNumber, RacePosition;
    /// <summary>0–255.</summary>
    public byte Accel, Brake, Clutch, HandBrake;
    /// <summary>0 marcha atrás, 1–10 marchas, 11 punto muerto.</summary>
    public byte Gear;
    /// <summary>−127 izquierda … 127 derecha.</summary>
    public sbyte Steer;
    public sbyte NormalizedDrivingLine, NormalizedAIBrakeDifference;

    // ---- Solo Forza Motorsport (2023)
    public bool HasTireWear;
    public Float4 TireWear;
    public int TrackOrdinal;

    /// <summary>
    /// Hay coche en marcha: IsRaceOn = 1, o motor girando o el coche moviéndose. FH6 manda IsRaceOn = 0 mientras
    /// conduces en libre (fuera de una carrera); FH4/FH5 mandaban paquetes con todo a cero en los menús.
    /// </summary>
    public readonly bool HasLiveData => IsRaceOn != 0 || CurrentEngineRpm > 1 || SpeedMs > 0.1f;

    /// <summary>Velocidad en m/s: la del Dash o, en Sled, el módulo de la velocidad del coche.</summary>
    public readonly float SpeedMs => HasDash ? Speed : MathF.Sqrt(VelocityX * VelocityX + VelocityY * VelocityY + VelocityZ * VelocityZ);

    /// <summary>Marcha como la usa el móvil: −1 R, 0 N, 1… (Forza: 0 R, 11 N).</summary>
    public readonly int PhoneGear => !HasDash ? 0 : Gear == 0 ? -1 : Gear >= 11 ? 0 : Gear;

    /// <summary>
    /// Clase como la enseña el juego. Horizon: D C B A S1 S2 y luego, en FH6 (doc oficial «0 D … 7 X», con la clase R
    /// nueva), R y X; en FH4/FH5 el 6 era X (solo PI 999), así que el 6 con PI 999 sigue siendo X. Motorsport: E…X (0–8).
    /// Captura real de FH6: CarClass 3 con PI 700 = A. Vacío si no se sabe.
    /// </summary>
    public readonly string ClassLetter
    {
        get
        {
            if (Layout is ForzaLayout.Horizon && CarClass == 6) return CarPerformanceIndex >= 999 ? "X" : "R";
            string[] names = Layout is ForzaLayout.Horizon ? ["D", "C", "B", "A", "S1", "S2", "R", "X"] : ["E", "D", "C", "B", "A", "S", "R", "P", "X"];
            return CarClass >= 0 && CarClass < names.Length ? names[CarClass] : "";
        }
    }
}

public static class ForzaPacketReader
{
    public const int SledLength = 232;
    public const int MotorsportDashLength = 311;
    public const int HorizonLength = 324;
    public const int Motorsport2023Length = 331;
    /// <summary>Lo que ocupa el bloque Dash (17 float + U16 + 9 bytes).</summary>
    public const int DashBlockLength = 79;
    /// <summary>Dónde empieza el Dash: justo tras el Sled (Motorsport) o 12 bytes más allá (Horizon).</summary>
    public const int MotorsportDashAt = 232, HorizonDashAt = 244;

    /// <summary>Longitudes documentadas; cualquier otra se avisa una vez en la consola.</summary>
    public static bool IsKnownLength(int length) => length is SledLength or MotorsportDashLength or HorizonLength or Motorsport2023Length;

    public static string Describe(ForzaLayout layout) => layout switch
    {
        ForzaLayout.Sled => "Sled",
        ForzaLayout.MotorsportDash => "Dash de Forza Motorsport 7",
        ForzaLayout.Horizon => "Forza Horizon",
        ForzaLayout.Motorsport2023 => "Dash de Forza Motorsport (2023)",
        _ => layout.ToString(),
    };

    /// <summary>
    /// Lee un paquete. Por longitud: 232 Sled, 311 FM7, 324 Horizon, 331 FM (2023). Con otra longitud se deduce:
    /// menos de 232 no vale; hasta 322 se lee como Sled o FM7; de 323 en adelante se prueba el Dash en 232 y en 244
    /// y se queda el que tenga sentido (la velocidad del Dash cuadra con la del Sled, gasolina entre 0 y 1…).
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> d, out ForzaPacket p)
    {
        p = default;
        int n = d.Length;
        if (n < SledLength) return false;

        p.Length = n;
        p.Guessed = !IsKnownLength(n);
        p.Layout = n switch
        {
            SledLength => ForzaLayout.Sled,
            MotorsportDashLength => ForzaLayout.MotorsportDash,
            HorizonLength => ForzaLayout.Horizon,
            Motorsport2023Length => ForzaLayout.Motorsport2023,
            < MotorsportDashLength => ForzaLayout.Sled,
            < HorizonDashAt + DashBlockLength => ForzaLayout.MotorsportDash,
            _ => Score(d, HorizonDashAt) >= Score(d, MotorsportDashAt) ? ForzaLayout.Horizon
                : n >= Motorsport2023Length ? ForzaLayout.Motorsport2023 : ForzaLayout.MotorsportDash,
        };

        p.IsRaceOn = I32(d, 0);
        p.TimestampMs = BinaryPrimitives.ReadUInt32LittleEndian(d[4..]);
        p.EngineMaxRpm = F32(d, 8);
        p.EngineIdleRpm = F32(d, 12);
        p.CurrentEngineRpm = F32(d, 16);
        p.AccelerationX = F32(d, 20);
        p.AccelerationY = F32(d, 24);
        p.AccelerationZ = F32(d, 28);
        p.VelocityX = F32(d, 32);
        p.VelocityY = F32(d, 36);
        p.VelocityZ = F32(d, 40);
        p.AngularVelocityX = F32(d, 44);
        p.AngularVelocityY = F32(d, 48);
        p.AngularVelocityZ = F32(d, 52);
        p.Yaw = F32(d, 56);
        p.Pitch = F32(d, 60);
        p.Roll = F32(d, 64);
        for (int w = 0; w < 4; w++)
        {
            p.SuspensionTravel[w] = F32(d, 68 + 4 * w);
            p.TireSlipRatio[w] = F32(d, 84 + 4 * w);
            p.WheelRotationSpeed[w] = F32(d, 100 + 4 * w);
            p.WheelOnRumbleStrip[w] = I32(d, 116 + 4 * w);
            p.WheelInPuddleDepth[w] = F32(d, 132 + 4 * w);
            p.SurfaceRumble[w] = F32(d, 148 + 4 * w);
            p.TireSlipAngle[w] = F32(d, 164 + 4 * w);
            p.TireCombinedSlip[w] = F32(d, 180 + 4 * w);
            p.SuspensionTravelMeters[w] = F32(d, 196 + 4 * w);
        }
        p.CarOrdinal = I32(d, 212);
        p.CarClass = I32(d, 216);
        p.CarPerformanceIndex = I32(d, 220);
        p.DrivetrainType = I32(d, 224);
        p.NumCylinders = I32(d, 228);

        if (p.Layout == ForzaLayout.Sled) return true;

        int o = p.Layout == ForzaLayout.Horizon ? HorizonDashAt : MotorsportDashAt;
        if (p.Layout == ForzaLayout.Horizon)
        {
            p.CarGroup = I32(d, 232);
            p.SmashableVelDiff = F32(d, 236);
            p.SmashableMass = F32(d, 240);
        }
        p.HasDash = true;
        p.PositionX = F32(d, o);
        p.PositionY = F32(d, o + 4);
        p.PositionZ = F32(d, o + 8);
        p.Speed = F32(d, o + 12);
        p.Power = F32(d, o + 16);
        p.Torque = F32(d, o + 20);
        for (int w = 0; w < 4; w++) p.TireTemp[w] = F32(d, o + 24 + 4 * w);
        p.Boost = F32(d, o + 40);
        p.Fuel = F32(d, o + 44);
        p.DistanceTraveled = F32(d, o + 48);
        p.BestLap = F32(d, o + 52);
        p.LastLap = F32(d, o + 56);
        p.CurrentLap = F32(d, o + 60);
        p.CurrentRaceTime = F32(d, o + 64);
        p.LapNumber = BinaryPrimitives.ReadUInt16LittleEndian(d[(o + 68)..]);
        p.RacePosition = d[o + 70];
        p.Accel = d[o + 71];
        p.Brake = d[o + 72];
        p.Clutch = d[o + 73];
        p.HandBrake = d[o + 74];
        p.Gear = d[o + 75];
        p.Steer = (sbyte)d[o + 76];
        p.NormalizedDrivingLine = (sbyte)d[o + 77];
        p.NormalizedAIBrakeDifference = (sbyte)d[o + 78];

        if (p.Layout == ForzaLayout.Motorsport2023 && n >= Motorsport2023Length)
        {
            p.HasTireWear = true;
            for (int w = 0; w < 4; w++) p.TireWear[w] = F32(d, 311 + 4 * w);
            p.TrackOrdinal = I32(d, 327);
        }
        return true;
    }

    /// <summary>Cuánto sentido tiene leer el Dash en <paramref name="at"/> (para longitudes desconocidas).</summary>
    internal static int Score(ReadOnlySpan<byte> d, int at)
    {
        if (d.Length < at + DashBlockLength) return -1;
        int score = 0;
        float vx = F32(d, 32), vy = F32(d, 36), vz = F32(d, 40);
        float sled = MathF.Sqrt(vx * vx + vy * vy + vz * vz);
        float speed = F32(d, at + 12);
        if (float.IsFinite(speed) && speed is >= 0 and < 200) score++;
        if (float.IsFinite(speed) && float.IsFinite(sled) && MathF.Abs(speed - sled) <= 0.5f + 0.05f * sled) score += 2;
        float fuel = F32(d, at + 44);
        if (float.IsFinite(fuel) && fuel is >= 0 and <= 1.001f) score++;
        bool temps = true;
        for (int w = 0; w < 4; w++) { float t = F32(d, at + 24 + 4 * w); temps &= float.IsFinite(t) && t is > -60 and < 1000; }
        if (temps) score++;
        if (d[at + 75] <= 11) score++;
        for (int i = 52; i <= 64; i += 4) { float s = F32(d, at + i); if (!float.IsFinite(s) || s is < 0 or > 1e6f) { score--; break; } }
        return score;
    }

    private static int I32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d[at..]);
    private static float F32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d[at..]);

    /// <summary>
    /// Escribe un paquete con el formato pedido (para la demo de Forza: así la demo pasa por el mismo lector que el
    /// juego y en las pruebas).
    /// </summary>
    public static byte[] Write(in ForzaPacket p, ForzaLayout layout)
    {
        int n = layout switch
        {
            ForzaLayout.Sled => SledLength,
            ForzaLayout.MotorsportDash => MotorsportDashLength,
            ForzaLayout.Horizon => HorizonLength,
            _ => Motorsport2023Length,
        };
        var b = new byte[n];
        var d = b.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(d, p.IsRaceOn);
        BinaryPrimitives.WriteUInt32LittleEndian(d[4..], p.TimestampMs);
        W(d, 8, p.EngineMaxRpm); W(d, 12, p.EngineIdleRpm); W(d, 16, p.CurrentEngineRpm);
        W(d, 20, p.AccelerationX); W(d, 24, p.AccelerationY); W(d, 28, p.AccelerationZ);
        W(d, 32, p.VelocityX); W(d, 36, p.VelocityY); W(d, 40, p.VelocityZ);
        W(d, 44, p.AngularVelocityX); W(d, 48, p.AngularVelocityY); W(d, 52, p.AngularVelocityZ);
        W(d, 56, p.Yaw); W(d, 60, p.Pitch); W(d, 64, p.Roll);
        for (int w = 0; w < 4; w++)
        {
            W(d, 68 + 4 * w, p.SuspensionTravel[w]);
            W(d, 84 + 4 * w, p.TireSlipRatio[w]);
            W(d, 100 + 4 * w, p.WheelRotationSpeed[w]);
            BinaryPrimitives.WriteInt32LittleEndian(d[(116 + 4 * w)..], (int)p.WheelOnRumbleStrip[w]);
            W(d, 132 + 4 * w, p.WheelInPuddleDepth[w]);
            W(d, 148 + 4 * w, p.SurfaceRumble[w]);
            W(d, 164 + 4 * w, p.TireSlipAngle[w]);
            W(d, 180 + 4 * w, p.TireCombinedSlip[w]);
            W(d, 196 + 4 * w, p.SuspensionTravelMeters[w]);
        }
        BinaryPrimitives.WriteInt32LittleEndian(d[212..], p.CarOrdinal);
        BinaryPrimitives.WriteInt32LittleEndian(d[216..], p.CarClass);
        BinaryPrimitives.WriteInt32LittleEndian(d[220..], p.CarPerformanceIndex);
        BinaryPrimitives.WriteInt32LittleEndian(d[224..], p.DrivetrainType);
        BinaryPrimitives.WriteInt32LittleEndian(d[228..], p.NumCylinders);
        if (layout == ForzaLayout.Sled) return b;

        int o = layout == ForzaLayout.Horizon ? HorizonDashAt : MotorsportDashAt;
        if (layout == ForzaLayout.Horizon)
        {
            BinaryPrimitives.WriteInt32LittleEndian(d[232..], p.CarGroup);
            W(d, 236, p.SmashableVelDiff); W(d, 240, p.SmashableMass);
        }
        W(d, o, p.PositionX); W(d, o + 4, p.PositionY); W(d, o + 8, p.PositionZ);
        W(d, o + 12, p.Speed); W(d, o + 16, p.Power); W(d, o + 20, p.Torque);
        for (int w = 0; w < 4; w++) W(d, o + 24 + 4 * w, p.TireTemp[w]);
        W(d, o + 40, p.Boost); W(d, o + 44, p.Fuel); W(d, o + 48, p.DistanceTraveled);
        W(d, o + 52, p.BestLap); W(d, o + 56, p.LastLap); W(d, o + 60, p.CurrentLap); W(d, o + 64, p.CurrentRaceTime);
        BinaryPrimitives.WriteUInt16LittleEndian(d[(o + 68)..], (ushort)p.LapNumber);
        d[o + 70] = (byte)p.RacePosition;
        d[o + 71] = p.Accel; d[o + 72] = p.Brake; d[o + 73] = p.Clutch; d[o + 74] = p.HandBrake;
        d[o + 75] = p.Gear; d[o + 76] = (byte)p.Steer;
        d[o + 77] = (byte)p.NormalizedDrivingLine; d[o + 78] = (byte)p.NormalizedAIBrakeDifference;
        if (layout == ForzaLayout.Motorsport2023)
        {
            for (int w = 0; w < 4; w++) W(d, 311 + 4 * w, p.TireWear[w]);
            BinaryPrimitives.WriteInt32LittleEndian(d[327..], p.TrackOrdinal);
        }
        return b;

        static void W(Span<byte> s, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(s[at..], v);
    }
}
