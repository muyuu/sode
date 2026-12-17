namespace Sode.Kit;

/// <summary>
/// ホットキーに使う修飾キー。値は <c>RegisterHotKey</c> に渡すものと同じで、保存にも使うので、変えない。
/// </summary>
[Flags]
public enum HotKeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>
/// ホットキーを設定できない、または設定しきれなかった理由。
/// </summary>
public enum HotKeyProblem
{
    /// <summary>修飾キーのほかにキーが無い。</summary>
    NoKey,

    /// <summary>修飾キーを 1 つも含まない。</summary>
    NoModifier,

    /// <summary>修飾キーが Shift だけ。文字を打つ操作と区別できない。</summary>
    ShiftOnly,

    /// <summary>登録できなかった。他のアプリか Windows が、同じ組み合わせを使っている。</summary>
    NotRegistered,

    /// <summary>変えて、効いているが、保存できなかった。プロセスが終わると失われる。</summary>
    NotSaved,
}

/// <summary>
/// ホットキーにするキーの組み合わせ。
/// </summary>
/// <param name="VirtualKey">キーを表す仮想キー コード（<c>VK_…</c>）。</param>
public readonly record struct HotKey(HotKeyModifiers Modifiers, int VirtualKey)
{
    /// <summary>既定のホットキー（Alt+Space）。</summary>
    public static HotKey Standard { get; } = new(HotKeyModifiers.Alt, 0x20);

    /// <summary>
    /// ホットキーにできない理由。できるときは <c>null</c>。
    /// </summary>
    public HotKeyProblem? Problem
    {
        get
        {
            if (VirtualKey is <= 0 or >= 0xFF || IsModifierKey(VirtualKey))
            {
                return HotKeyProblem.NoKey;
            }

            return Modifiers switch
            {
                HotKeyModifiers.None => HotKeyProblem.NoModifier,
                HotKeyModifiers.Shift => HotKeyProblem.ShiftOnly,
                _ => null,
            };
        }
    }

    /// <summary>
    /// <paramref name="virtualKey"/> が、Ctrl・Alt・Shift・Win のどれかのキーか。
    /// </summary>
    public static bool IsModifierKey(int virtualKey) =>
        virtualKey is (>= 0x10 and <= 0x12) or (>= 0xA0 and <= 0xA5) or 0x5B or 0x5C;

    /// <summary>
    /// 「Alt+Space」「Ctrl+Shift+V」のような表示。
    /// </summary>
    /// <param name="typedCharacter">
    /// 仮想キー コードを受け取り、今のキーボードの配列でそのキーが打つ文字を返す。文字を打たないキーでは
    /// <c>null</c>。記号のキーは、配列によって打つ文字が違う。
    /// </param>
    public string ToDisplayString(Func<int, char?> typedCharacter)
    {
        var parts = new List<string>();

        if (Modifiers.HasFlag(HotKeyModifiers.Windows))
        {
            parts.Add("Win");
        }
        if (Modifiers.HasFlag(HotKeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }
        if (Modifiers.HasFlag(HotKeyModifiers.Alt))
        {
            parts.Add("Alt");
        }
        if (Modifiers.HasFlag(HotKeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        parts.Add(KeyName(typedCharacter));

        return string.Join("+", parts);
    }

    private string KeyName(Func<int, char?> typedCharacter)
    {
        switch (VirtualKey)
        {
            // 数字と英字のキーの仮想キー コードは、その文字のコードと同じ。
            case (>= '0' and <= '9') or (>= 'A' and <= 'Z'):
                return ((char)VirtualKey).ToString();

            case >= 0x60 and <= 0x69:
                return $"テンキー {VirtualKey - 0x60}";

            case >= 0x70 and <= 0x87:
                return $"F{VirtualKey - 0x70 + 1}";
        }

        if (KeyNames.TryGetValue(VirtualKey, out var name))
        {
            return name;
        }

        return typedCharacter(VirtualKey) is { } character
            && !char.IsControl(character) && !char.IsWhiteSpace(character)
            ? char.ToUpperInvariant(character).ToString()
            : $"キー 0x{VirtualKey:X2}";
    }

    // キーボードの配列によらず、同じ名前で表すキー。
    private static readonly Dictionary<int, string> KeyNames = new()
    {
        [0x08] = "Backspace",
        [0x09] = "Tab",
        [0x0D] = "Enter",
        [0x13] = "Pause",
        [0x14] = "CapsLock",
        [0x1B] = "Esc",
        [0x1C] = "変換",
        [0x1D] = "無変換",
        [0x20] = "Space",
        [0x21] = "PageUp",
        [0x22] = "PageDown",
        [0x23] = "End",
        [0x24] = "Home",
        [0x25] = "←",
        [0x26] = "↑",
        [0x27] = "→",
        [0x28] = "↓",
        [0x2C] = "PrintScreen",
        [0x2D] = "Insert",
        [0x2E] = "Delete",
        [0x5D] = "メニュー",
        [0x6A] = "テンキー *",
        [0x6B] = "テンキー +",
        [0x6D] = "テンキー -",
        [0x6E] = "テンキー .",
        [0x6F] = "テンキー /",
        [0x90] = "NumLock",
        [0x91] = "ScrollLock",
    };
}
