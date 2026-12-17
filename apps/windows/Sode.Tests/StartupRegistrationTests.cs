using Microsoft.Win32;

namespace Sode.Tests;

public class StartupRegistrationTests
{
    // Windows が読む Run キーには書かない。書くと、テストを実行したユーザーのサインイン時に起動してしまう。
    [Fact]
    public void 登録と解除と_有効か無効かの記録の読み取りができる()
    {
        var root = $@"Software\sode-tests-{Guid.NewGuid()}";
        var registration = new StartupRegistration(root);
        try
        {
            registration.Unregister();
            Assert.Null(registration.Command);
            Assert.Null(registration.Approval);

            registration.Register("\"C:\\a b\\Sode.exe\" --startup");
            Assert.Equal("\"C:\\a b\\Sode.exe\" --startup", registration.Command);

            using (var approval = Registry.CurrentUser.CreateSubKey($@"{root}\Explorer\StartupApproved\Run"))
            {
                approval.SetValue("sode", new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary);
            }
            Assert.Equal(new byte[] { 3, 0, 0, 0 }, registration.Approval);

            registration.Unregister();
            Assert.Null(registration.Command);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }
}
