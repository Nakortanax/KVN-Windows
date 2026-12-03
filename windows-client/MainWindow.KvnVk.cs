using System;
using System.Windows;

namespace VPNSL.Windows;

public partial class MainWindow
{
    private void RefreshVkLoginStatus()
    {
        if (VkStatusText is null) return;
        var active = KvnVkAccountStore.Load() is not null;
        VkStatusText.Text = active ? "VK: авторизация сохранена" : "VK: требуется вход в аккаунт";
    }

    private bool OpenVkLogin()
    {
        if (_engine.IsActive || _awgTunnel.IsActive || _awgBusy) return false;
        var dialog = new KvnVkLoginWindow { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Session is null) return false;
        KvnVkAccountStore.Save(dialog.Session);
        RefreshVkLoginStatus();
        AppendLog("[VK] Авторизация получена. Токен защищён Windows DPAPI.");
        return true;
    }

    private bool EnsureVkAccount()
    {
        if (!_settings.VkLoginEnabled) return true;
        if (KvnVkAccountStore.Load() is not null) return true;
        return OpenVkLogin();
    }

    private void VkLogin_Click(object sender, RoutedEventArgs e) => OpenVkLogin();

    private void VkLogout_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.IsActive || _awgTunnel.IsActive) return;
        KvnVkAccountStore.Clear();
        RefreshVkLoginStatus();
        AppendLog("[VK] Токен локальной авторизации удалён.");
    }
}
