using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SimDash.Telemetry;

// Estructuras oficiales de la memoria compartida de Assetto Corsa (SDK de Kunos, versión 1.7+,
// la que sigue usando AC 1.16 con CSP). En C son `#pragma pack(4)` y `wchar_t` de 2 bytes,
// así que aquí: Sequential, Pack = 4 y char (UTF-16). Las cadenas `wchar_t[33]` miden 66 bytes y
// dejan 2 bytes de relleno antes del siguiente int/float: de ahí que `replayTimeMultiplier` esté
// en 244 y no en 242. Los tests comprueban todos los offsets contra un volcado hecho a mano.
//
// Tamaños: física 712 (580 hasta localVelocity, lo de AC 1.7; el resto, de AC 1.14+), gráficos 296, estática 684 bytes.

[InlineArray(2)] public struct Float2 { private float _e; }
[InlineArray(3)] public struct Float3 { private float _e; }
[InlineArray(4)] public struct Float4 { private float _e; }
[InlineArray(5)] public struct Float5 { private float _e; }
[InlineArray(12)] public struct Float12 { private float _e; }
// CharSet.Unicode para que también el marshalling (Marshal.OffsetOf, P/Invoke) cuente 2 bytes por carácter.
[InlineArray(15), StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct WChar15 { private char _e; }
[InlineArray(33), StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct WChar33 { private char _e; }

/// <summary>Ruedas: 0 delantera izquierda, 1 delantera derecha, 2 trasera izquierda, 3 trasera derecha.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcPhysics
{
    public int PacketId;
    public float Gas;
    public float Brake;
    public float Fuel;
    /// <summary>0 = marcha atrás, 1 = punto muerto, 2 = primera…</summary>
    public int Gear;
    public int Rpms;
    public float SteerAngle;
    public float SpeedKmh;
    public Float3 Velocity;
    /// <summary>X lateral, Y vertical, Z longitudinal (en G).</summary>
    public Float3 AccG;
    public Float4 WheelSlip;
    public Float4 WheelLoad;
    /// <summary>psi.</summary>
    public Float4 WheelsPressure;
    public Float4 WheelAngularSpeed;
    public Float4 TyreWear;
    public Float4 TyreDirtyLevel;
    public Float4 TyreCoreTemperature;
    public Float4 CamberRad;
    public Float4 SuspensionTravel;
    public float Drs;
    /// <summary>Nivel de TC (0 = desactivado).</summary>
    public float Tc;
    public float Heading;
    public float Pitch;
    public float Roll;
    public float CgHeight;
    public Float5 CarDamage;
    public int NumberOfTyresOut;
    public int PitLimiterOn;
    /// <summary>Nivel de ABS (0 = desactivado).</summary>
    public float Abs;
    public float KersCharge;
    public float KersInput;
    public int AutoShifterOn;
    public Float2 RideHeight;
    public float TurboBoost;
    public float Ballast;
    public float AirDensity;
    public float AirTemp;
    public float RoadTemp;
    public Float3 LocalAngularVel;
    public float FinalFF;
    public float PerformanceMeter;
    public int EngineBrake;
    public int ErsRecoveryLevel;
    public int ErsPowerLevel;
    public int ErsHeatCharging;
    public int ErsIsCharging;
    public float KersCurrentKJ;
    public int DrsAvailable;
    public int DrsEnabled;
    public Float4 BrakeTemp;
    public float Clutch;
    public Float4 TyreTempI;
    public Float4 TyreTempM;
    public Float4 TyreTempO;
    public int IsAIControlled;
    public Float12 TyreContactPoint;
    public Float12 TyreContactNormal;
    public Float12 TyreContactHeading;
    public float BrakeBias;
    public Float3 LocalVelocity;
    // ---- Añadido en versiones posteriores del SDK (AC 1.14+). Con un AC que no lo publique, la memoria es más corta
    // y estos campos se quedan a 0 (ver ReadStruct).
    public int P2PActivations;
    public int P2PStatus;
    public int CurrentMaxRpm;
    public Float4 Mz;
    public Float4 Fx;
    public Float4 Fy;
    public Float4 SlipRatio;
    /// <summary>Ángulo de deriva de cada rueda (grados).</summary>
    public Float4 SlipAngle;
    public int TcInAction;
    public int AbsInAction;
    public Float4 SuspensionDamage;
    public Float4 TyreTemp;
}

public static class AcStatus
{
    public const int Off = 0, Replay = 1, Live = 2, Pause = 3;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcGraphics
{
    public int PacketId;
    public int Status;
    public int Session;
    public WChar15 CurrentTime;
    public WChar15 LastTime;
    public WChar15 BestTime;
    public WChar15 Split;
    public int CompletedLaps;
    public int Position;
    /// <summary>Milisegundos.</summary>
    public int ICurrentTime;
    public int ILastTime;
    public int IBestTime;
    public float SessionTimeLeft;
    public float DistanceTraveled;
    public int IsInPit;
    public int CurrentSectorIndex;
    public int LastSectorTime;
    public int NumberOfLaps;
    public WChar33 TyreCompound;
    public float ReplayTimeMultiplier;
    /// <summary>0..1 a lo largo de la vuelta.</summary>
    public float NormalizedCarPosition;
    public Float3 CarCoordinates;
    public float PenaltyTime;
    public int Flag;
    public int IdealLineOn;
    public int IsInPitLane;
    public float SurfaceGrip;
    public int MandatoryPitDone;
    public float WindSpeed;
    public float WindDirection;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcStatic
{
    public WChar15 SmVersion;
    public WChar15 AcVersion;
    public int NumberOfSessions;
    public int NumCars;
    public WChar33 CarModel;
    public WChar33 Track;
    public WChar33 PlayerName;
    public WChar33 PlayerSurname;
    public WChar33 PlayerNick;
    public int SectorCount;
    public float MaxTorque;
    public float MaxPower;
    public int MaxRpm;
    public float MaxFuel;
    public Float4 SuspensionMaxTravel;
    public Float4 TyreRadius;
    public float MaxTurboBoost;
    public float Deprecated1;
    public float Deprecated2;
    public int PenaltiesEnabled;
    public float AidFuelRate;
    public float AidTireRate;
    public float AidMechanicalDamage;
    public int AidAllowTyreBlankets;
    public float AidStability;
    public int AidAutoClutch;
    public int AidAutoBlip;
    public int HasDrs;
    public int HasErs;
    public int HasKers;
    public float KersMaxJ;
    public int EngineBrakeSettingsCount;
    public int ErsPowerControllerCount;
    public float TrackSplineLength;
    public WChar33 TrackConfiguration;
    public float ErsMaxJ;
    public int IsTimedRace;
    public int HasExtraLap;
    public WChar33 CarSkin;
    public int ReversedGridPositions;
    public int PitWindowStart;
    public int PitWindowEnd;
}

/// <summary>
/// Estado del coche que publica la app de CSP «SimDash» (csp/SimDash/SimDash.lua) en
/// <c>Local\AcTools.CSP.Limited.SimDash.v1</c>. La memoria compartida oficial de AC no dice nada de
/// luces, intermitentes ni limpias: eso solo lo sabe CSP. Misma disposición que el `layout` del .lua.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CspCarState
{
    public const string MappingName = @"Local\AcTools.CSP.Limited.SimDash.v1";
    public const int CurrentVersion = 1;

    public int Version;
    /// <summary>Sube en cada fotograma del juego; si no cambia, AC está parado o en pausa.</summary>
    public int Counter;
    public int Flags;
    public int WiperMode;
    public int WiperModes;
    public int TcMode;
    public int TcModes;
    public int AbsMode;
    public int AbsModes;
    public float RpmLimiter;
    public int GearCount;
    public float SpeedLimiter;

    public readonly bool Has(CspFlags f) => (Flags & (int)f) != 0;
}

[Flags]
public enum CspFlags
{
    Headlights = 1 << 0,
    HighBeams = 1 << 1,
    TurnLeft = 1 << 2,
    TurnRight = 1 << 3,
    Hazards = 1 << 4,
    /// <summary>Fase encendida del parpadeo de intermitentes (para sincronizar el testigo).</summary>
    BlinkPhase = 1 << 5,
    Horn = 1 << 6,
    TcInAction = 1 << 7,
    AbsInAction = 1 << 8,
    PitLimiter = 1 << 9,
    EngineLimiter = 1 << 10,
    HasTurningLights = 1 << 11,
    HasLowBeams = 1 << 12,
    ExtraA = 1 << 13,
    ExtraB = 1 << 14,
    InPitLane = 1 << 15,
}

public static class AcText
{
    public static string Read(ReadOnlySpan<char> s)
    {
        int end = s.IndexOf('\0');
        return new string(end < 0 ? s : s[..end]);
    }

    public static void Write(Span<char> dst, string value)
    {
        dst.Clear();
        value.AsSpan(0, Math.Min(value.Length, dst.Length - 1)).CopyTo(dst);
    }

    /// <summary>Lee una estructura de un volcado. Si el volcado es más corto (otra versión de AC), lo que falta queda a cero.</summary>
    public static T ReadStruct<T>(ReadOnlySpan<byte> src) where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        if (src.Length >= size) return MemoryMarshal.Read<T>(src);
        T value = default;
        src.CopyTo(MemoryMarshal.AsBytes(new Span<T>(ref value)));
        return value;
    }
}
