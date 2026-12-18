using System.Text.Json;

namespace SimDash.Telemetry;

// Pestaña «Drift» del móvil. El PC solo calcula lo que necesita el paquete crudo del juego (el ángulo de derrape con
// la velocidad en ejes del coche, suavizado y con umbral de velocidad) y lo manda en un mensaje propio,
// {"t":"drift",…}, para que el módulo «drift» se pueda apagar por móvil sin tocar la telemetría de «conducción».
// Lo que depende de los gustos de cada uno (zona buena, bloqueo de dirección, contravolante ideal, aviso de trompo,
// resumen de cada derrape y mejores marcas) lo hace el móvil: src/SimDash/web/drift.js.
//
// Convenio común, el mismo para Forza y AC (cada juego se convierte a este en DriftInput.From*):
//   · Lateral > 0 = la velocidad apunta a la DERECHA del coche; ángulo > 0 igual. Derrapando en una curva a la
//     izquierda el morro apunta hacia dentro, la velocidad sale hacia la derecha del coche y el ángulo es positivo.
//   · Dirección > 0 = volante a la DERECHA. Así el contravolante tiene el mismo signo que el ángulo.

/// <summary>Lo que usa la pestaña Drift de un fotograma, ya en el convenio común (ver arriba).</summary>
public readonly record struct DriftInput
{
    /// <summary>m/s en ejes del coche: lateral (+ derecha) y longitudinal (+ adelante).</summary>
    public float Lateral { get; init; }
    public float Longitudinal { get; init; }
    /// <summary>Velocidad de guiñada en rad/s (el signo no se usa: el móvil solo mira su valor).</summary>
    public float YawRate { get; init; }
    /// <summary>Dirección −1 (izquierda) … 1 (derecha); null si el juego no la da.</summary>
    public float? Steer { get; init; }
    /// <summary>Acelerador 0–1.</summary>
    public float Throttle { get; init; }
    /// <summary>Freno de mano 0–1; null si el juego no lo da (AC).</summary>
    public float? Handbrake { get; init; }
    /// <summary>Deslizamiento de las traseras (izquierda, derecha): 0 agarre total, 1 o más sin agarre; null si no se sabe.</summary>
    public float? SlipRearLeft { get; init; }
    public float? SlipRearRight { get; init; }

    public float SpeedMs => MathF.Sqrt(Lateral * Lateral + Longitudinal * Longitudinal);

    /// <summary>
    /// Forza Data Out (doc oficial): VelocityX/Z en ejes del coche con X a la derecha y Z hacia delante; Steer −127
    /// izquierda … 127 derecha; AngularVelocityY = guiñada. El deslizamiento trasero es TireCombinedSlip (ruedas 2 y 3),
    /// ya normalizado por el juego (más de 1 = sin agarre): incluye el patinar de la rueda con gas, que en un derrape
    /// es casi todo.
    /// </summary>
    public static DriftInput FromForza(in ForzaPacket f) => new()
    {
        Lateral = Finite(f.VelocityX),
        Longitudinal = Finite(f.VelocityZ),
        YawRate = Finite(f.AngularVelocityY),
        Steer = f.HasDash ? f.Steer / 127f : null,
        Throttle = f.HasDash ? f.Accel / 255f : 0,
        Handbrake = f.HasDash ? f.HandBrake / 255f : null,
        SlipRearLeft = Math.Clamp(Finite(f.TireCombinedSlip[2]), 0, 10),
        SlipRearRight = Math.Clamp(Finite(f.TireCombinedSlip[3]), 0, 10),
    };

    /// <summary>Ángulo de deriva (grados) a partir del cual un neumático de AC se considera sin agarre: 1 en el móvil.</summary>
    public const float AcPeakSlipAngleDeg = 8;

    /// <summary>
    /// Assetto Corsa (memoria compartida): localVelocity y localAngularVel en ejes del coche, steerAngle de −1 a 1 y
    /// slipAngle por rueda (grados; solo en las versiones de AC que lo publican, si no queda a 0). AC usa ejes de mano
    /// derecha con Z hacia delante, así que su X apunta a la izquierda: se le cambia el signo. Sin freno de mano.
    /// Sin comprobar todavía con una captura real de AC (la prioridad es Forza): ver README → Drift.
    /// </summary>
    public static DriftInput FromAc(in AcPhysics p)
    {
        float rl = MathF.Abs(Finite(p.SlipAngle[2])), rr = MathF.Abs(Finite(p.SlipAngle[3]));
        bool hasSlip = rl > 0 || rr > 0;
        return new()
        {
            Lateral = -Finite(p.LocalVelocity[0]),
            Longitudinal = Finite(p.LocalVelocity[2]),
            YawRate = Finite(p.LocalAngularVel[1]),
            Steer = Math.Clamp(Finite(p.SteerAngle), -1, 1),
            Throttle = Math.Clamp(Finite(p.Gas), 0, 1),
            Handbrake = null,
            SlipRearLeft = hasSlip ? Math.Min(rl / AcPeakSlipAngleDeg, 10) : null,
            SlipRearRight = hasSlip ? Math.Min(rr / AcPeakSlipAngleDeg, 10) : null,
        };
    }

    private static float Finite(float v) => float.IsFinite(v) ? v : 0;
}

/// <summary>
/// Ángulo de derrape: atan2(lateral, longitudinal) en grados (−180…180), con umbral de velocidad (por debajo vale 0:
/// parado o maniobrando el vector de velocidad apunta a cualquier sitio) y un suavizado exponencial ligero.
/// </summary>
public sealed class DriftAngle(DriftConfig config)
{
    /// <summary>Por debajo del umbral hay que bajar esto más para volver a cero (que no parpadee justo en el umbral).</summary>
    public const float HysteresisKmh = 3;

    private bool _valid;
    private float _angle, _yaw;

    /// <summary>¿Va lo bastante rápido como para que el ángulo signifique algo?</summary>
    public bool Valid => _valid;
    /// <summary>Grados, suavizado. 0 si no es válido.</summary>
    public float Angle => _angle;
    /// <summary>rad/s, suavizado con el mismo tiempo que el ángulo.</summary>
    public float YawRate => _yaw;

    /// <summary>El ángulo crudo, sin umbral ni suavizado.</summary>
    public static float RawAngle(float lateral, float longitudinal) =>
        MathF.Atan2(lateral, longitudinal) * (180 / MathF.PI);

    public void Reset() { _valid = false; _angle = 0; _yaw = 0; }

    public void Update(in DriftInput input, double dt)
    {
        float kmh = input.SpeedMs * 3.6f;
        float min = Math.Max(0, config.MinSpeedKmh);
        bool valid = _valid ? kmh >= min - HysteresisKmh : kmh >= min;
        if (!valid) { Reset(); return; }

        float raw = RawAngle(input.Lateral, input.Longitudinal);
        if (!_valid)
        {
            // Recién pasado el umbral: sin arrastrar el cero de antes.
            _valid = true;
            _angle = raw;
            _yaw = input.YawRate;
            return;
        }
        float a = Alpha(dt);
        // Por el camino corto: de 179° a −179° son 2°, no 358° (trompo de espaldas).
        _angle = Wrap(_angle + Wrap(raw - _angle) * a);
        _yaw += (input.YawRate - _yaw) * a;
    }

    private float Alpha(double dt)
    {
        double tau = Math.Max(0, config.SmoothingMs) / 1000.0;
        return tau <= 0 ? 1 : (float)(1 - Math.Exp(-Math.Max(dt, 0) / tau));
    }

    private static float Wrap(float deg)
    {
        deg %= 360;
        if (deg > 180) deg -= 360;
        else if (deg <= -180) deg += 360;
        return deg;
    }
}

/// <summary>El mensaje {"t":"drift"} del móvil.</summary>
public static class DriftWire
{
    /// <summary>
    /// {"t":"drift","gm":"forza"|"ac","v":0|1,"a":grados,"yr":°/s,"spd":km/h,"str":−1…1,"thr":0–1,"hbk":0–1,"rl":…,"rr":…}.
    /// "v":0 = por debajo del umbral de velocidad (el ángulo va a 0). "yr" es el valor absoluto de la guiñada.
    /// "str", "hbk", "rl" y "rr" faltan si el juego no los da.
    /// </summary>
    public static void Write(Utf8JsonWriter w, Game game, in DriftInput input, DriftAngle angle)
    {
        w.WriteStartObject();
        w.WriteString("t", "drift");
        w.WriteString("gm", game == Game.Forza ? "forza" : "ac");
        w.WriteNumber("v", angle.Valid ? 1 : 0);
        w.WriteNumber("a", Math.Round(angle.Angle, 1));
        w.WriteNumber("yr", Math.Round(Math.Abs(angle.YawRate) * 180 / Math.PI, 1));
        w.WriteNumber("spd", Math.Round(input.SpeedMs * 3.6, 1));
        if (input.Steer is { } s) w.WriteNumber("str", Math.Round(s, 3));
        w.WriteNumber("thr", Math.Round(input.Throttle, 2));
        if (input.Handbrake is { } h) w.WriteNumber("hbk", Math.Round(h, 2));
        if (input.SlipRearLeft is { } rl) w.WriteNumber("rl", Math.Round(rl, 2));
        if (input.SlipRearRight is { } rr) w.WriteNumber("rr", Math.Round(rr, 2));
        w.WriteEndObject();
    }
}
