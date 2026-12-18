using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SimDash.Telemetry;

namespace SimDash.Tests;

/// <summary>
/// Las estructuras tienen que casar byte a byte con las de AC (SharedFileOut.h, pack 4, wchar_t de 2 bytes).
/// Los offsets esperados están calculados a mano a partir del SDK, no sacados del propio código.
/// </summary>
public class AcStructsTests
{
    [Fact]
    public void Sizes_match_the_AC_SDK()
    {
        Assert.Equal(712, Unsafe.SizeOf<AcPhysics>());
        Assert.Equal(296, Unsafe.SizeOf<AcGraphics>());
        Assert.Equal(684, Unsafe.SizeOf<AcStatic>());
        Assert.Equal(48, Unsafe.SizeOf<CspCarState>());
    }

    [Theory]
    [InlineData(nameof(AcPhysics.Gear), 16)]
    [InlineData(nameof(AcPhysics.Rpms), 20)]
    [InlineData(nameof(AcPhysics.SpeedKmh), 28)]
    [InlineData(nameof(AcPhysics.AccG), 44)]
    [InlineData(nameof(AcPhysics.WheelsPressure), 88)]
    [InlineData(nameof(AcPhysics.TyreCoreTemperature), 152)]
    [InlineData(nameof(AcPhysics.Tc), 204)]
    [InlineData(nameof(AcPhysics.CarDamage), 224)]
    [InlineData(nameof(AcPhysics.PitLimiterOn), 248)]
    [InlineData(nameof(AcPhysics.Abs), 252)]
    [InlineData(nameof(AcPhysics.TurboBoost), 276)]
    [InlineData(nameof(AcPhysics.BrakeTemp), 348)]
    [InlineData(nameof(AcPhysics.Clutch), 364)]
    [InlineData(nameof(AcPhysics.TyreContactPoint), 420)]
    [InlineData(nameof(AcPhysics.BrakeBias), 564)]
    [InlineData(nameof(AcPhysics.LocalVelocity), 568)]
    [InlineData(nameof(AcPhysics.P2PActivations), 580)]
    [InlineData(nameof(AcPhysics.SlipRatio), 640)]
    [InlineData(nameof(AcPhysics.SlipAngle), 656)]
    [InlineData(nameof(AcPhysics.TyreTemp), 696)]
    public void Physics_offsets(string field, int offset) =>
        Assert.Equal(offset, (int)Marshal.OffsetOf<AcPhysics>(field));

    [Theory]
    [InlineData(nameof(AcGraphics.CurrentTime), 12)]
    [InlineData(nameof(AcGraphics.Split), 102)]
    [InlineData(nameof(AcGraphics.CompletedLaps), 132)]
    [InlineData(nameof(AcGraphics.ICurrentTime), 140)]
    [InlineData(nameof(AcGraphics.NumberOfLaps), 172)]
    [InlineData(nameof(AcGraphics.TyreCompound), 176)]
    // wchar_t[33] acaba en 242: dos bytes de relleno hasta el float.
    [InlineData(nameof(AcGraphics.ReplayTimeMultiplier), 244)]
    [InlineData(nameof(AcGraphics.NormalizedCarPosition), 248)]
    [InlineData(nameof(AcGraphics.Flag), 268)]
    [InlineData(nameof(AcGraphics.IsInPitLane), 276)]
    [InlineData(nameof(AcGraphics.WindDirection), 292)]
    public void Graphics_offsets(string field, int offset) =>
        Assert.Equal(offset, (int)Marshal.OffsetOf<AcGraphics>(field));

    [Theory]
    [InlineData(nameof(AcStatic.AcVersion), 30)]
    [InlineData(nameof(AcStatic.NumberOfSessions), 60)]
    [InlineData(nameof(AcStatic.CarModel), 68)]
    [InlineData(nameof(AcStatic.Track), 134)]
    [InlineData(nameof(AcStatic.PlayerNick), 332)]
    [InlineData(nameof(AcStatic.SectorCount), 400)]
    [InlineData(nameof(AcStatic.MaxRpm), 412)]
    [InlineData(nameof(AcStatic.MaxFuel), 416)]
    [InlineData(nameof(AcStatic.TrackConfiguration), 524)]
    [InlineData(nameof(AcStatic.ErsMaxJ), 592)]
    [InlineData(nameof(AcStatic.CarSkin), 604)]
    [InlineData(nameof(AcStatic.ReversedGridPositions), 672)]
    [InlineData(nameof(AcStatic.PitWindowEnd), 680)]
    public void Static_offsets(string field, int offset) =>
        Assert.Equal(offset, (int)Marshal.OffsetOf<AcStatic>(field));

    [Fact]
    public void Parses_a_hand_built_physics_dump()
    {
        var dump = new byte[580];
        I32(dump, 0, 1234);          // packetId
        F32(dump, 4, 0.75f);         // gas
        F32(dump, 12, 37.5f);        // fuel
        I32(dump, 16, 4);            // gear: 4 = tercera
        I32(dump, 20, 6543);         // rpms
        F32(dump, 28, 187.3f);       // speedKmh
        F32(dump, 44, -1.1f);        // accG[0]
        F32(dump, 52, 0.4f);         // accG[2]
        F32(dump, 88, 27.5f);        // wheelsPressure[0]
        F32(dump, 100, 28.25f);      // wheelsPressure[3]
        F32(dump, 152, 81f);         // tyreCoreTemperature[0]
        F32(dump, 164, 92.5f);       // tyreCoreTemperature[3]
        F32(dump, 204, 0.2f);        // tc
        I32(dump, 248, 1);           // pitLimiterOn
        F32(dump, 252, 0.3f);        // abs
        F32(dump, 276, 1.2f);        // turboBoost
        F32(dump, 360, 512f);        // brakeTemp[3]
        F32(dump, 364, 0.5f);        // clutch
        F32(dump, 576, 9.9f);        // localVelocity[2], último float

        var p = AcText.ReadStruct<AcPhysics>(dump);

        Assert.Equal(1234, p.PacketId);
        Assert.Equal(0.75f, p.Gas);
        Assert.Equal(37.5f, p.Fuel);
        Assert.Equal(4, p.Gear);
        Assert.Equal(6543, p.Rpms);
        Assert.Equal(187.3f, p.SpeedKmh);
        Assert.Equal(-1.1f, p.AccG[0]);
        Assert.Equal(0.4f, p.AccG[2]);
        Assert.Equal(27.5f, p.WheelsPressure[0]);
        Assert.Equal(28.25f, p.WheelsPressure[3]);
        Assert.Equal(81f, p.TyreCoreTemperature[0]);
        Assert.Equal(92.5f, p.TyreCoreTemperature[3]);
        Assert.Equal(0.2f, p.Tc);
        Assert.Equal(1, p.PitLimiterOn);
        Assert.Equal(0.3f, p.Abs);
        Assert.Equal(1.2f, p.TurboBoost);
        Assert.Equal(512f, p.BrakeTemp[3]);
        Assert.Equal(0.5f, p.Clutch);
        Assert.Equal(9.9f, p.LocalVelocity[2]);
    }

    [Fact]
    public void Parses_a_hand_built_graphics_dump_with_wide_strings_and_padding()
    {
        var dump = new byte[296];
        I32(dump, 4, AcStatus.Live);
        W16(dump, 12, "1:23.456", 15);    // currentTime
        I32(dump, 132, 7);                // completedLaps
        I32(dump, 140, 83456);            // iCurrentTime
        I32(dump, 144, 81234);            // iLastTime
        I32(dump, 148, 80999);            // iBestTime
        W16(dump, 176, "Semislicks (SM)", 33);
        F32(dump, 244, 1f);               // replayTimeMultiplier (tras el relleno)
        F32(dump, 248, 0.625f);           // normalizedCarPosition
        I32(dump, 276, 1);                // isInPitLane
        F32(dump, 292, 270f);             // windDirection

        var g = AcText.ReadStruct<AcGraphics>(dump);

        Assert.Equal(AcStatus.Live, g.Status);
        Assert.Equal("1:23.456", AcText.Read(g.CurrentTime));
        Assert.Equal(7, g.CompletedLaps);
        Assert.Equal(83456, g.ICurrentTime);
        Assert.Equal(81234, g.ILastTime);
        Assert.Equal(80999, g.IBestTime);
        Assert.Equal("Semislicks (SM)", AcText.Read(g.TyreCompound));
        Assert.Equal(1f, g.ReplayTimeMultiplier);
        Assert.Equal(0.625f, g.NormalizedCarPosition);
        Assert.Equal(1, g.IsInPitLane);
        Assert.Equal(270f, g.WindDirection);
    }

    [Fact]
    public void Parses_a_hand_built_static_dump()
    {
        var dump = new byte[684];
        W16(dump, 0, "1.7", 15);
        W16(dump, 30, "1.16", 15);
        W16(dump, 68, "ks_toyota_supra_mkiv", 33);
        W16(dump, 134, "shuto_revival_project_beta", 33);
        I32(dump, 412, 7400);
        F32(dump, 416, 70f);
        W16(dump, 524, "c1_inner", 33);
        F32(dump, 592, 123f);
        W16(dump, 604, "00_red", 33);
        I32(dump, 680, 9);

        var s = AcText.ReadStruct<AcStatic>(dump);

        Assert.Equal("1.7", AcText.Read(s.SmVersion));
        Assert.Equal("1.16", AcText.Read(s.AcVersion));
        Assert.Equal("ks_toyota_supra_mkiv", AcText.Read(s.CarModel));
        Assert.Equal("shuto_revival_project_beta", AcText.Read(s.Track));
        Assert.Equal(7400, s.MaxRpm);
        Assert.Equal(70f, s.MaxFuel);
        Assert.Equal("c1_inner", AcText.Read(s.TrackConfiguration));
        Assert.Equal(123f, s.ErsMaxJ);
        Assert.Equal("00_red", AcText.Read(s.CarSkin));
        Assert.Equal(9, s.PitWindowEnd);
    }

    [Fact]
    public void A_shorter_dump_from_an_older_version_leaves_missing_fields_at_zero()
    {
        var dump = new byte[200];
        I32(dump, 20, 5000);
        var p = AcText.ReadStruct<AcPhysics>(dump);
        Assert.Equal(5000, p.Rpms);
        Assert.Equal(0f, p.Clutch);
        Assert.Equal(0f, p.LocalVelocity[2]);
    }

    [Fact]
    public void Strings_without_terminator_use_the_whole_buffer()
    {
        var dump = new byte[684];
        W16(dump, 68, new string('x', 33), 33);
        var s = AcText.ReadStruct<AcStatic>(dump);
        Assert.Equal(new string('x', 33), AcText.Read(s.CarModel));
        Assert.Equal("", AcText.Read(s.Track));
    }

    [Fact]
    public void Csp_state_flags_decode()
    {
        var dump = new byte[48];
        I32(dump, 0, CspCarState.CurrentVersion);
        I32(dump, 8, (int)(CspFlags.Headlights | CspFlags.TurnLeft | CspFlags.BlinkPhase));
        I32(dump, 12, 2);        // wiperMode
        F32(dump, 36, 7200f);    // rpmLimiter
        var c = AcText.ReadStruct<CspCarState>(dump);
        Assert.True(c.Has(CspFlags.Headlights));
        Assert.True(c.Has(CspFlags.TurnLeft));
        Assert.False(c.Has(CspFlags.TurnRight));
        Assert.Equal(2, c.WiperMode);
        Assert.Equal(7200f, c.RpmLimiter);
    }

    private static void I32(byte[] b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
    private static void F32(byte[] b, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), v);

    private static void W16(byte[] b, int at, string s, int capacity)
    {
        Assert.True(s.Length <= capacity);
        Encoding.Unicode.GetBytes(s).CopyTo(b, at);
    }
}
