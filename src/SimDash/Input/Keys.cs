using System.Collections.Frozen;

namespace SimDash.Input;

/// <summary>
/// Una tecla física. <see cref="Scan"/> es el scancode del set 1 en un teclado US (el que usa
/// DirectInput/raw input); las teclas con prefijo E0 llevan <see cref="Extended"/>. <see cref="Vk"/>
/// es el virtual-key de Windows, que es lo que guardan AC (controls.ini, KEY=0x4C) y CSP ("NumPad7").
/// En Windows el scancode real se recalcula con la distribución de teclado activa (ver WindowsKeySender), salvo
/// con <see cref="Physical"/>: entonces se manda <see cref="Scan"/> tal cual, la posición en un teclado US.
/// </summary>
public readonly record struct Key(string Name, ushort Vk, ushort Scan, bool Extended = false, bool Physical = false)
{
    public bool IsModifier => Vk is Keys.VkShift or Keys.VkControl or Keys.VkMenu;
    public bool IsNumPad => Vk is >= 0x60 and <= 0x69 or 0x6E;
    public override string ToString() => Name;
}

public static class Keys
{
    public const ushort VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12;

    public static readonly Key Ctrl = new("Ctrl", VkControl, 0x1D);
    public static readonly Key Shift = new("Shift", VkShift, 0x2A);
    public static readonly Key Alt = new("Alt", VkMenu, 0x38);

    private static readonly FrozenDictionary<string, Key> ByName = Build();

    public static bool TryGet(string name, out Key key) => ByName.TryGetValue(name.Trim(), out key);

    public static IEnumerable<string> Names => ByName.Keys.Order(StringComparer.OrdinalIgnoreCase);

    private static FrozenDictionary<string, Key> Build()
    {
        var d = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase);
        void Add(Key k, params string[] aliases)
        {
            d[k.Name] = k;
            foreach (var a in aliases) d[a] = k;
        }

        // Letras (scancodes por filas del teclado).
        const string row1 = "QWERTYUIOP", row2 = "ASDFGHJKL", row3 = "ZXCVBNM";
        for (int i = 0; i < row1.Length; i++) Add(new(row1[i].ToString(), row1[i], (ushort)(0x10 + i)));
        for (int i = 0; i < row2.Length; i++) Add(new(row2[i].ToString(), row2[i], (ushort)(0x1E + i)));
        for (int i = 0; i < row3.Length; i++) Add(new(row3[i].ToString(), row3[i], (ushort)(0x2C + i)));

        // Fila de números: D1..D9, D0 (nombres de .NET/CSP) o "1".."0".
        for (int n = 1; n <= 9; n++) Add(new($"D{n}", (ushort)('0' + n), (ushort)(0x01 + n)), n.ToString());
        Add(new("D0", '0', 0x0B), "0");

        // F1–F10 consecutivas, F11–F12 aparte, F13–F24 (no existen en teclados normales: ideales para asignar).
        for (int n = 1; n <= 10; n++) Add(new($"F{n}", (ushort)(0x70 + n - 1), (ushort)(0x3B + n - 1)));
        Add(new("F11", 0x7A, 0x57));
        Add(new("F12", 0x7B, 0x58));
        for (int n = 13; n <= 23; n++) Add(new($"F{n}", (ushort)(0x70 + n - 1), (ushort)(0x64 + n - 13)));
        Add(new("F24", 0x87, 0x76));

        // Teclado numérico (sin E0). Con Bloq Num desactivado Windows las traduciría a flechas: lo resuelve WindowsKeySender.
        ushort[] numScans = [0x52, 0x4F, 0x50, 0x51, 0x4B, 0x4C, 0x4D, 0x47, 0x48, 0x49];
        for (int n = 0; n <= 9; n++) Add(new($"NumPad{n}", (ushort)(0x60 + n), numScans[n]), $"Num{n}");
        Add(new("Multiply", 0x6A, 0x37), "NumMultiply");
        Add(new("Add", 0x6B, 0x4E), "NumAdd", "NumPlus");
        Add(new("Subtract", 0x6D, 0x4A), "NumSubtract", "NumMinus");
        Add(new("Decimal", 0x6E, 0x53), "NumDecimal");
        Add(new("Divide", 0x6F, 0x35, true), "NumDivide");
        Add(new("NumEnter", 0x0D, 0x1C, true));

        // Flechas y bloque de edición (E0).
        Add(new("Left", 0x25, 0x4B, true), "←", "Izquierda");
        Add(new("Up", 0x26, 0x48, true), "↑", "Arriba");
        Add(new("Right", 0x27, 0x4D, true), "→", "Derecha");
        Add(new("Down", 0x28, 0x50, true), "↓", "Abajo");
        Add(new("Insert", 0x2D, 0x52, true), "Ins");
        Add(new("Delete", 0x2E, 0x53, true), "Del", "Supr");
        Add(new("Home", 0x24, 0x47, true), "Inicio");
        Add(new("End", 0x23, 0x4F, true), "Fin");
        Add(new("PageUp", 0x21, 0x49, true), "Prior", "RePag");
        Add(new("PageDown", 0x22, 0x51, true), "Next", "AvPag");

        Add(new("Space", 0x20, 0x39), "Espacio");
        Add(new("Enter", 0x0D, 0x1C), "Return", "Intro");
        Add(new("Escape", 0x1B, 0x01), "Esc");
        Add(new("Tab", 0x09, 0x0F));
        Add(new("Back", 0x08, 0x0E), "Backspace");
        Add(new("Pause", 0x13, 0x45), "Pausa");
        Add(new("Scroll", 0x91, 0x46), "ScrollLock");

        // Teclas OEM con nombres de .NET (los que escribe CSP en sus ini). Su posición física depende de la distribución.
        Add(new("Oemtilde", 0xC0, 0x29), "Oem3");
        Add(new("OemMinus", 0xBD, 0x0C));
        Add(new("Oemplus", 0xBB, 0x0D), "OemPlus");
        Add(new("OemOpenBrackets", 0xDB, 0x1A), "Oem4");
        Add(new("OemCloseBrackets", 0xDD, 0x1B), "Oem6");
        Add(new("OemPipe", 0xDC, 0x2B), "Oem5");
        Add(new("OemSemicolon", 0xBA, 0x27), "Oem1");
        Add(new("OemQuotes", 0xDE, 0x28), "Oem7");
        Add(new("Oemcomma", 0xBC, 0x33), "OemComma");
        Add(new("OemPeriod", 0xBE, 0x34));
        Add(new("OemQuestion", 0xBF, 0x35), "Oem2");
        Add(new("OemBackslash", 0xE2, 0x56), "Oem102");

        // Modificadores (los genéricos se envían como el izquierdo).
        Add(Ctrl, "Control", "Ctl", "LCtrl", "LControlKey", "ControlKey");
        Add(Shift, "LShift", "LShiftKey", "ShiftKey", "Mayús", "Mayus");
        Add(Alt, "Menu", "LAlt", "LMenu");
        Add(new("RCtrl", 0xA3, 0x1D, true), "RControlKey");
        Add(new("RShift", 0xA1, 0x36), "RShiftKey");
        Add(new("RAlt", 0xA5, 0x38, true), "RMenu", "AltGr");

        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>Combinación «Ctrl+Shift+T»: modificadores (Ctrl, Shift, Alt, en ese orden) y una tecla principal.</summary>
public sealed record KeyCombo(IReadOnlyList<Key> Modifiers, Key Key)
{
    public static KeyCombo Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Combinación vacía.");
        // "+" suelto como tecla no existe en CSP (se llama Oemplus o Add), así que "+" siempre separa.
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Any(p => p.Length == 0)) throw new FormatException($"Combinación mal escrita: «{text}».");

        var keys = new List<Key>(parts.Length);
        foreach (var p in parts)
        {
            if (!Keys.TryGet(p, out var k)) throw new FormatException($"Tecla desconocida «{p}» en «{text}».");
            keys.Add(k);
        }

        var main = keys[^1];
        var mods = keys[..^1];
        if (mods.Any(m => !IsModifierLike(m)))
            throw new FormatException($"En «{text}» solo la última tecla puede no ser Ctrl/Shift/Alt.");
        if (mods.Distinct().Count() != mods.Count)
            throw new FormatException($"Modificador repetido en «{text}».");

        // Orden canónico: Ctrl, Shift, Alt (como los escribe CSP).
        mods.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
        return new KeyCombo(mods, main);
    }

    private static bool IsModifierLike(Key k) => k.IsModifier || k.Vk is 0xA3 or 0xA1 or 0xA5;

    private static int Rank(Key k) => k.Vk switch
    {
        Keys.VkControl or 0xA3 => 0,
        Keys.VkShift or 0xA1 => 1,
        _ => 2,
    };

    /// <summary>Pulsaciones para apretar: modificadores y luego la tecla.</summary>
    public IReadOnlyList<KeyStroke> Press()
    {
        var list = new List<KeyStroke>(Modifiers.Count + 1);
        foreach (var m in Modifiers) list.Add(new(m, Up: false));
        list.Add(new(Key, Up: false));
        return list;
    }

    /// <summary>Pulsaciones para soltar: la tecla y luego los modificadores al revés.</summary>
    public IReadOnlyList<KeyStroke> Release()
    {
        var list = new List<KeyStroke>(Modifiers.Count + 1) { new(Key, Up: true) };
        for (int i = Modifiers.Count - 1; i >= 0; i--) list.Add(new(Modifiers[i], Up: true));
        return list;
    }

    public override string ToString() => string.Join("+", Modifiers.Select(m => m.Name).Append(Key.Name));

    /// <summary>
    /// La misma combinación, pero por posición: cada tecla se pulsa donde está en un teclado US, sea cual sea la
    /// distribución. Para juegos que leen scancodes (Forza): su «=» es la tecla a la izquierda de Retroceso también
    /// en un teclado español, donde esa tecla escribe «¡».
    /// </summary>
    public KeyCombo AtUsPositions() => new([.. Modifiers.Select(m => m with { Physical = true })], Key with { Physical = true });
}

public readonly record struct KeyStroke(Key Key, bool Up);
