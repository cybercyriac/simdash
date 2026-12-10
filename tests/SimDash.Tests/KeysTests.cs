using System.Runtime.InteropServices;
using SimDash.Input;

namespace SimDash.Tests;

public class KeysTests
{
    [Theory]
    // tecla, VK de Windows, scancode set 1, extendida (E0)
    [InlineData("L", 0x4C, 0x26, false)]
    [InlineData("H", 0x48, 0x23, false)]
    [InlineData("Q", 0x51, 0x10, false)]
    [InlineData("M", 0x4D, 0x32, false)]
    [InlineData("D1", 0x31, 0x02, false)]
    [InlineData("0", 0x30, 0x0B, false)]
    [InlineData("F1", 0x70, 0x3B, false)]
    [InlineData("F10", 0x79, 0x44, false)]
    [InlineData("F11", 0x7A, 0x57, false)]
    [InlineData("F12", 0x7B, 0x58, false)]
    [InlineData("F13", 0x7C, 0x64, false)]
    [InlineData("F23", 0x86, 0x6E, false)]
    [InlineData("F24", 0x87, 0x76, false)]
    [InlineData("Left", 0x25, 0x4B, true)]
    [InlineData("Right", 0x27, 0x4D, true)]
    [InlineData("Up", 0x26, 0x48, true)]
    [InlineData("Down", 0x28, 0x50, true)]
    [InlineData("NumPad0", 0x60, 0x52, false)]
    [InlineData("NumPad1", 0x61, 0x4F, false)]
    [InlineData("NumPad2", 0x62, 0x50, false)]
    [InlineData("NumPad7", 0x67, 0x47, false)]
    [InlineData("Add", 0x6B, 0x4E, false)]
    [InlineData("Divide", 0x6F, 0x35, true)]
    [InlineData("Home", 0x24, 0x47, true)]
    [InlineData("Oemtilde", 0xC0, 0x29, false)]
    [InlineData("Space", 0x20, 0x39, false)]
    public void Key_table(string name, int vk, int scan, bool extended)
    {
        Assert.True(Keys.TryGet(name, out var k), name);
        Assert.Equal(vk, k.Vk);
        Assert.Equal(scan, k.Scan);
        Assert.Equal(extended, k.Extended);
    }

    [Fact]
    public void Simple_key()
    {
        var c = KeyCombo.Parse("L");
        Assert.Empty(c.Modifiers);
        Assert.Equal(0x26, c.Key.Scan);
    }

    [Fact]
    public void Csp_turn_signal_is_alt_plus_extended_left()
    {
        var c = KeyCombo.Parse("Alt+Left");
        Assert.Equal([Keys.Alt], c.Modifiers);
        Assert.Equal(0x38, c.Modifiers[0].Scan);
        Assert.Equal(0x4B, c.Key.Scan);
        Assert.True(c.Key.Extended);
    }

    [Fact]
    public void Modifiers_are_case_insensitive_and_sorted_ctrl_shift_alt()
    {
        var c = KeyCombo.Parse("alt + shift + ctrl + t");
        Assert.Equal([Keys.Ctrl, Keys.Shift, Keys.Alt], c.Modifiers);
        Assert.Equal("Ctrl+Shift+Alt+T", c.ToString());
    }

    [Fact]
    public void Numpad_two_and_down_arrow_share_scancode_but_not_extended_flag()
    {
        var num = KeyCombo.Parse("Alt+NumPad2").Key;
        var down = KeyCombo.Parse("Alt+Down").Key;
        Assert.Equal(num.Scan, down.Scan);
        Assert.False(num.Extended);
        Assert.True(down.Extended);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Banana")]
    [InlineData("L+Ctrl")]
    [InlineData("L+K")]
    [InlineData("Alt+Alt+L")]
    public void Invalid_combos_are_rejected(string text) =>
        Assert.Throws<FormatException>(() => KeyCombo.Parse(text));

    [Fact]
    public void Press_holds_modifiers_first_and_release_lets_go_in_reverse()
    {
        var c = KeyCombo.Parse("Ctrl+Shift+T");
        Assert.Equal(["Ctrl↓", "Shift↓", "T↓"], c.Press().Select(Show));
        Assert.Equal(["T↑", "Shift↑", "Ctrl↑"], c.Release().Select(Show));
    }

    [Fact]
    public void Every_default_action_has_a_valid_binding()
    {
        var (actions, errors) = ActionDef.FromConfig(SimDashConfig.DefaultActions());
        Assert.Empty(errors);
        Assert.All(actions, a =>
        {
            Assert.NotNull(a.Combo);
            Assert.NotEqual(0, a.Combo!.Key.Scan);
        });
        Assert.Equal(actions.Count, actions.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void Defaults_use_the_AC_and_CSP_factory_keys()
    {
        var byId = SimDashConfig.DefaultActions().ToDictionary(a => a.Id, a => a.Keys);
        Assert.Equal("L", byId["luces"]);
        Assert.Equal("H", byId["claxon"]);
        Assert.Equal("Alt+Left", byId["intermitente_izq"]);
        Assert.Equal("Alt+Right", byId["intermitente_der"]);
        Assert.Equal("Alt+Down", byId["warning"]);
        Assert.Equal("Alt+L", byId["largas"]);
        Assert.Equal("Alt+NumPad2", byId["limpias_mas"]);
    }

    [Fact]
    public void SendInput_struct_has_the_native_x64_size()
    {
        Assert.Equal(IntPtr.Size == 8 ? 40 : 28, Marshal.SizeOf<NativeInput>());
    }

    [Fact]
    public void SendInput_entries_use_scancodes_with_extended_and_keyup_flags()
    {
        var c = KeyCombo.Parse("Alt+Left");
        var down = KeyInputBuilder.Build(c.Press(), k => (k.Scan, k.Extended), numLockOn: true);
        var up = KeyInputBuilder.Build(c.Release(), k => (k.Scan, k.Extended), numLockOn: true);

        Assert.All(down.Concat(up), i => Assert.Equal(NativeInput.Keyboard, i.Type));
        Assert.Equal(0x38, down[0].U.Keyboard.Scan);
        Assert.Equal(KeybdInput.ScanCode, down[0].U.Keyboard.Flags);
        Assert.Equal(0x4B, down[1].U.Keyboard.Scan);
        Assert.Equal(KeybdInput.ScanCode | KeybdInput.ExtendedKey, down[1].U.Keyboard.Flags);
        Assert.Equal(KeybdInput.ScanCode | KeybdInput.ExtendedKey | KeybdInput.KeyUp, up[0].U.Keyboard.Flags);
        Assert.Equal(KeybdInput.ScanCode | KeybdInput.KeyUp, up[1].U.Keyboard.Flags);
    }

    [Fact]
    public void Numpad_keys_fall_back_to_virtual_key_when_numlock_is_off()
    {
        var c = KeyCombo.Parse("Alt+NumPad2");
        var off = KeyInputBuilder.Build(c.Press(), k => (k.Scan, k.Extended), numLockOn: false);
        var on = KeyInputBuilder.Build(c.Press(), k => (k.Scan, k.Extended), numLockOn: true);

        // Con Bloq Num apagado, el scancode 0x50 sería «flecha abajo»: se manda la VK de NumPad2.
        Assert.Equal(0x62, off[1].U.Keyboard.Vk);
        Assert.Equal(0u, off[1].U.Keyboard.Flags & KeybdInput.ScanCode);
        Assert.Equal(KeybdInput.ScanCode, on[1].U.Keyboard.Flags);
        // Alt sigue yendo por scancode.
        Assert.Equal(KeybdInput.ScanCode, off[0].U.Keyboard.Flags);
    }

    private static string Show(KeyStroke s) => s.Key.Name + (s.Up ? "↑" : "↓");
}
