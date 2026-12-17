using Microsoft.Win32;
using Sode.Kit;

namespace Sode;

/// <summary>
/// レジストリの <c>Run</c> キーにある、今のユーザーの登録。
/// </summary>
internal sealed class StartupRegistration : IStartupRegistration
{
    private const string ValueName = "sode";

    private readonly string _runKey;
    private readonly string _approvalKey;

    public StartupRegistration()
        : this(@"Software\Microsoft\Windows\CurrentVersion")
    {
    }

    /// <param name="root">
    /// <c>Run</c> と <c>Explorer\StartupApproved\Run</c> のキーを持つ、<c>HKEY_CURRENT_USER</c> の下のキー。
    /// </param>
    internal StartupRegistration(string root)
    {
        _runKey = $@"{root}\Run";
        _approvalKey = $@"{root}\Explorer\StartupApproved\Run";
    }

    public string? Command => Read(_runKey) as string;

    public byte[]? Approval => Read(_approvalKey) as byte[];

    public void Register(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_runKey);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    public void Unregister()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_runKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static object? Read(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);

        return key?.GetValue(ValueName);
    }
}
