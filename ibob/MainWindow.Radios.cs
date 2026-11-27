using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Security.Credentials;

namespace Ibob;

// One row in the Wi-Fi / Bluetooth list. Strength (0.3–1) fades the icon for weaker signals.
public record PanelItem(string Glyph, string Name, string Detail, double Strength, bool Active, object Source)
{
    public FontWeight Weight => Active ? FontWeights.SemiBold : FontWeights.Normal;
}

// The lists behind the › on the Wi-Fi and Bluetooth chips (Home → quick settings).
public partial class MainWindow
{
    const string WifiGlyph = "", BluetoothGlyph = "";
    WiFiAdapter wifiAdapter;
    WiFiAvailableNetwork pendingNetwork;   // a secured network waiting for its password
    string listMode;                       // "wifi" or "bluetooth" while the list is open

    void OpenWifiList(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowList("wifi"); }
    void OpenBluetoothList(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowList("bluetooth"); }

    async void ShowList(string mode)
    {
        listMode = mode;
        MusicView.Visibility = QuickView.Visibility = Visibility.Collapsed;
        ListPanel.Visibility = Visibility.Visible;
        PasswordRow.Visibility = Visibility.Collapsed;
        ListPanelTitle.Text = mode == "wifi" ? "Wi-Fi" : "Bluetooth";
        ListPanelStatus.Text = "Looking…";
        PanelList.ItemsSource = null;
        ShowListToggle();
        if (mode == "wifi") await ShowNetworks(); else await ShowDevices();
    }

    void CloseListPanel(object sender, RoutedEventArgs e)
    {
        listMode = null;
        ListPanel.Visibility = Visibility.Collapsed;
        ShowHomeScreen(quick: true);
    }

    // The On/Off button in the list's header controls the same radio as the chip.
    void ShowListToggle()
    {
        var radio = listMode == "wifi" ? wifi : bluetooth;
        bool on = radio?.State == RadioState.On;
        ListPanelToggleText.Text = on ? "On" : "Off";
        ListPanelToggle.Background = on ? Blue : Gray;
    }

    async void ListPanelToggleClicked(object sender, RoutedEventArgs e)
    {
        await Toggle(listMode == "wifi" ? wifi : bluetooth);
        ShowListToggle();
        await Task.Delay(1500);   // give the radio a moment before listing again
        if (listMode == "wifi") await ShowNetworks(); else if (listMode == "bluetooth") await ShowDevices();
    }

    // ---------- Wi-Fi ----------

    async Task ShowNetworks()
    {
        try
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed) { ListPanelStatus.Text = "Windows didn't allow access"; return; }
            wifiAdapter ??= (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
            if (wifiAdapter == null) { ListPanelStatus.Text = "No Wi-Fi adapter"; return; }

            await wifiAdapter.ScanAsync();
            var connected = await wifiAdapter.NetworkAdapter.GetConnectedProfileAsync();
            string current = connected?.WlanConnectionProfileDetails?.GetConnectedSsid() ?? connected?.ProfileName;

            var all = wifiAdapter.NetworkReport.AvailableNetworks;
            var named = all.Where(n => n.Ssid.Length > 0)
                .GroupBy(n => n.Ssid).Select(g => g.OrderByDescending(n => n.SignalBars).First())   // one row per network name
                .OrderByDescending(n => n.Ssid == current).ThenByDescending(n => n.SignalBars)
                .Select(n => new PanelItem(
                    WifiGlyph, n.Ssid,
                    n.Ssid == current ? "Connected" : IsOpen(n) ? "Open" : "Secured",
                    0.3 + 0.7 * n.SignalBars / 4.0, n.Ssid == current, n))
                .ToList();

            PanelList.ItemsSource = named;
            // Recent Windows versions hide network names from apps unless Location is allowed for them.
            ListPanelStatus.Text = all.Count > 0 && named.Count == 0 ? "Turn on Location for apps to see names" : $"{named.Count} nearby";
        }
        catch (Exception ex) { ListPanelStatus.Text = "Couldn't scan: " + ex.Message; }
    }

    static bool IsOpen(WiFiAvailableNetwork network) =>
        network.SecuritySettings.NetworkAuthenticationType is Windows.Networking.Connectivity.NetworkAuthenticationType.Open80211
            or Windows.Networking.Connectivity.NetworkAuthenticationType.None;

    // Saved and open networks connect straight away; a new secured one asks for its password below the list.
    async void PanelItemClicked(object sender, MouseButtonEventArgs e)
    {
        var item = (PanelItem)((FrameworkElement)sender).DataContext;
        if (item.Source is not WiFiAvailableNetwork network)
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });   // Windows only lets its own Settings connect devices
            return;
        }
        if (item.Active) return;

        ListPanelStatus.Text = $"Connecting to {network.Ssid}…";
        var result = await wifiAdapter.ConnectAsync(network, WiFiReconnectionKind.Automatic);
        if (result.ConnectionStatus == WiFiConnectionStatus.Success) { await ShowNetworks(); RefreshControls(); return; }

        if (!IsOpen(network))
        {
            pendingNetwork = network;
            PasswordHint.Text = $"Password for {network.Ssid}";
            WifiPassword.Clear();
            PasswordRow.Visibility = Visibility.Visible;
            ListPanelStatus.Text = "";
            Activate();   // so you can type the password
            WifiPassword.Focus();
        }
        else ListPanelStatus.Text = "Couldn't connect";
    }

    async void ConnectWithPassword(object sender, RoutedEventArgs e)
    {
        if (pendingNetwork == null || WifiPassword.Password.Length == 0) return;
        ListPanelStatus.Text = $"Connecting to {pendingNetwork.Ssid}…";
        var result = await wifiAdapter.ConnectAsync(pendingNetwork, WiFiReconnectionKind.Automatic, new PasswordCredential { Password = WifiPassword.Password });
        WifiPassword.Clear();
        if (result.ConnectionStatus == WiFiConnectionStatus.Success)
        {
            PasswordRow.Visibility = Visibility.Collapsed;
            pendingNetwork = null;
            await ShowNetworks();
            RefreshControls();
        }
        else ListPanelStatus.Text = result.ConnectionStatus == WiFiConnectionStatus.InvalidCredential ? "Wrong password" : "Couldn't connect";
    }

    void WifiPasswordChanged(object sender, RoutedEventArgs e) =>
        PasswordHint.Visibility = WifiPassword.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    void WifiPasswordKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ConnectWithPassword(null, null);
    }

    // ---------- Bluetooth ----------

    // Paired devices and whether each is connected right now.
    async Task ShowDevices()
    {
        try
        {
            var paired = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
            var items = new List<PanelItem>();
            foreach (var info in paired)
            {
                using var device = await BluetoothDevice.FromIdAsync(info.Id);
                bool connected = device?.ConnectionStatus == BluetoothConnectionStatus.Connected;
                items.Add(new PanelItem(BluetoothGlyph, info.Name, connected ? "Connected" : "Paired", connected ? 1 : 0.45, connected, info));
            }
            PanelList.ItemsSource = items.OrderByDescending(i => i.Active).ThenBy(i => i.Name).ToList();
            ListPanelStatus.Text = items.Count == 0 ? "No paired devices" : "Click one to manage it";
        }
        catch (Exception ex) { ListPanelStatus.Text = "Couldn't list devices: " + ex.Message; }
    }
}
