#Requires -Version 5.1
<#
EMBED Services Dashboard - Enhanced Edition (Optimized)
Version 1 was just a simple service monitor. This version is a full-featured WPF dashboard for monitoring and controlling EMBED Windows services.
Version 2 is a complete rewrite with a modern WPF interface, service dependency awareness, and many new features.
WPF dashboard for monitoring and controlling EMBED Windows services.
Features: Minimize-to-Tray, Status History Panel, Service Control Panel, health colors,
Support Snapshots (auto-cleanup), Remote Services control, persistent History logs.
v2.18: per-service Restart button, Devices tab shows TeamViewer services only,
       Support Login on the SQL tab (add / reset an EMBED login without opening SQL).
v2.19: Readers tab hides old readers with no swiper unit, pings each reader (Online column replaces Status),
       Connect (RDP) joins the signed-in user's session instead of locking them out,
       Support Login: fixed "Embed" prefix, new logins are created as support users (user_type 1).
v2.20: Support Login prefix is EMBED (all caps) and Add / Reset also sets existing logins to support (user_type 1),
       Open UniFi starts the UniFi app on this server first and waits for it, default address https://localhost:8443.
v2.21: Station Snapshot on the Devices tab - pulls the newest logs from a station (ECS7\<station>\Logs),
       zips them, and lists what looks wrong in plain words (rules in Dashboard\LogFindings.json).
v2.22: Station Snapshot uses the PC's real hostname and pulls ONLY the Kiosk logs (ECS7\Kiosk\Logs) - it no longer
       falls back to other Logs folders such as InfinityHWAUpdateService. Top-bar Snapshot button removed.
v2.23: CenterEdge Gateway (ECS-CenterEdgeGatewaySvc) added to the Services tab and to Start All.
       Remote services on a station now show the Print Spooler as well as TeamViewer.
       Station Snapshot pulls POS logs (ECS7\POS\Logs) and Prizes logs (ECS7\RedPro\Logs or ECS7\POS\RedPro\Logs)
       as well as the Kiosk logs - pick which ones on the snapshot panel.
       SQL tab: LOG REDUCTION shrinks the transaction log only (never the data file, never the recovery model),
       after a backup-age check (the exact rule changed in v2.23.1 - see below).
       SQL tab: BACKUP CLEANUP deletes the oldest .bak files, always keeping the newest ones (removed again in v2.23.2).
       Settings tab: the shrink target, the backup guard window and the backup cleanup rules.
v2.23.1: Station Snapshot works out by itself which system the station runs (station name first, then which logs are
       on the disk and which were written today) - the Kiosk / POS / Prizes ticks are gone, and a log type the
       station does not have is skipped without a row. Prizes logs are read from ECS7\POS\RedPro\Logs first, then
       ECS7\RedPro\Logs. Log Reduction is now a gate, not a warning: it is BLOCKED unless a FULL backup of the
       database finished within the window on the Settings tab (a recent log or differential backup is not enough).
       "Only offer a shrink above (MB)" removed. Backup cleanup now defaults to 7 days. The shrink has a 15 minute
       cap and says why when it stops above the target.
v2.23.2: BACKUP CLEANUP removed from the SQL tab and from the Settings tab, together with its rules and its saved
       config. Log Reduction (shrinks the log only, gated on a recent FULL backup) is unchanged.
v2.23.3: Station Snapshot ships the team's known-errors list as a built-in list, written to Dashboard\LogFindings.json on
       the first snapshot and upgraded in place when the list changes (the replaced file is kept as a .bak). One error
       is one row with one hit count and its numbered resolution steps; a finding that keeps coming back also shows
       its rate ("about every 10s") next to the raw count, so a retry loop reads as one fault.
v2.23.4: Known-errors list cut back to the failures worth calling an error (14 down to 9). Removed: the note acceptor
       poll ("no devices found"), because a kiosk with no bill acceptor is a normal setup and was not a fault;
       bill-acceptor category fragments, the kiosk "technical issues" catch-all (the snapshot already lists unknown
       error lines), scanner "does not exist" and "USB Virtual COM", the printer entry, "parked transaction" (normal
       activity) and "ECS General Service" (the Services tab already watches that service). Card dispenser and
       scanner failures are now Warning, not Error: they degrade the station without stopping it.
v2.23.5: Station Snapshot lists the main finding only - an Error beats a Warning and the most frequent wins - and
       puts everything else behind a "Show All (N)" button in the panel footer, so a station with nothing wrong
       reads in one line. Copy for Ticket and the snapshot's 00_Findings.txt still carry every finding, and the
       status line says how many are behind the button. A new snapshot starts collapsed again.
v2.23.6: Station Snapshot now also reads ECS7\Logs - the "ESAdmin folder" the apps switch to a few seconds after
       starting. They write their startup lines into their own folder, say "Standard Logging is now starting", and
       keep logging in ECS7\Logs with the station name in front (PRIZES_REDPRO1_<date>.log, SALES_POS1_..., Kiosk1
       Log ...). Reading only the application folder meant anything that went wrong after startup - a scanner or
       payment fault - was never in the file the dashboard read. Each source takes only its own files from that
       folder (Kiosk*, SALES*, PRIZES*), and the newest file across both folders is the one that gets read.
v2.23.7: RedPro keeps a separate "RedPro - Error Log - <date>.log" and it is read too now (Prizes picks up RedPro* files
       as well). Its blocks are understood: every "ECS Debug Message:" block becomes a finding, because that file has
       no severity column and no "Exception" keyword, so its lines used to read as ordinary chatter and a fault in it
       could never be listed. A scanner whose port will not open ("Error Opening Serial Port" / "The port 'COM11'
       does not exist.") is matched by name and is an Error again rather than a Warning - without the scanner the
       station cannot redeem.
v2.23.8: A REDPRO machine - prizes only, no POS - is a station type of its own: it reads the prizes logs and is named
       RedPro instead of falling through to "Unknown", which is what the name hint used to do (REDPRO matched no
       pattern and the RedPOS type needs POS logs it does not have). Both layouts the team confirmed are probed:
       a REDPOS til keeps its prizes logs in ECS7\POS\RedPro\Logs, a REDPRO machine in ECS7\RedPro\Logs.
v2.23.9: Station Snapshot now says what it looked for. The detail pane, the copied ticket and 00_Findings.txt list every
       log source with how many files it found and in which folder, and a source that was skipped says which folders
       were checked - so a station that will not give up its prizes logs can be diagnosed instead of guessed at. A
       folder that exists but cannot be read now reports the error instead of being passed over in silence.
v2.23.10: If neither usual prizes folder has anything, Station Snapshot searches under ECS7 (3 levels deep) for PRIZES*
       and RedPro* files and reads them where it finds them, saying so in the source line. A station whose prizes
       install sits somewhere slightly different no longer looks like a station with no prizes logs at all.
v2.23.11: A RedPOS has six prizes log families and five slots, and "RedPro - Error Log" is only written when something
       fails, so it always lost the race for the last slot against the live cashier logs and was never pulled. The
       RedPro error log is now pulled on top of the count, because that is the file that says what broke. Its dated
       name ("RedPro - Error Log - 2026-11-05") is recognised as one family too, so yesterday's and last week's
       copies are not dragged in with it - only the newest is read. Raise "Logs to pull" for more cashier logs.
v2.25: Combines the v2.23.11 station snapshots, software deployment, CenterEdge service, and full-backup-gated
    transaction-log reduction with the v2.22.15 Event Viewer, remote-admin tasks, program-log viewer, and
    per-service CPU, memory, and disk-rate monitoring, including AnyDesk service monitoring. History entries
    reload from retained daily CSV logs when the dashboard starts.
    v2.25.2: Minor fixes and improvements to station snapshot and log handling. Also removed duplicate sql log entries.
v2.25.3: Minor fixes and improvements to station snapshot and log handling.
v2.25.9: Minor fixes and improvements to station snapshot and log handling. added in exe detection and handling.
v2.25.10: Continued improvements to station snapshot, log handling, and exe detection.
v2.25.11: Adding FileZilla Server FTP server monitoring to the list (FileZilla Server)
v2.26.0: Added initial support for VLAN monitoring and packet capture capabilities within the dashboard.
v2.26.4: Minor fixes and improvements to VLAN monitoring and packet capture features.
v2.26.5: Minor fixes and improvements to the UniFi API intergration
v2.26.6: Added monitored services and improved handling of service recovery and auto-start attempts.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Assemblies
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
# Packaged (ps2exe) builds run inside the exe itself rather than powershell.exe
$script:ExePath = ''
try {
    $mainModule = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
    if ([IO.Path]::GetFileName($mainModule) -notmatch '^(powershell|pwsh|powershell_ise)\.exe$') { $script:ExePath = $mainModule }
} catch {}
# Elevation check
$script:IsAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $script:IsAdmin) {
    if ($script:ExePath) { Start-Process -FilePath $script:ExePath -Verb RunAs }
    else { Start-Process powershell -Verb RunAs -WindowStyle Hidden -ArgumentList "-NoProfile -File `"$PSCommandPath`"" }
    exit
}
# Hide the console window when this process owns it (not when started from an existing terminal)
try {
    Add-Type -Namespace Native -Name Win -MemberDefinition @'
[DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
[DllImport("kernel32.dll")] public static extern uint GetConsoleProcessList(uint[] list, uint count);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
'@
    $consoleWindow = [Native.Win]::GetConsoleWindow()
    if ($consoleWindow -ne [IntPtr]::Zero -and [Native.Win]::GetConsoleProcessList((New-Object 'uint32[]' 4), 4) -le 1) { [void][Native.Win]::ShowWindow($consoleWindow, 0) }
} catch {}
$script:AppVersion = '2.26.6'
$script:SelfPath   = $PSCommandPath      # used by the updater to replace this file
# Service definitions
$script:ServiceDefs = @(
    [ordered]@{ Name = 'ECSGenSvc';                 Display = 'EMBED General Service';      Group = 'Core' }
    [ordered]@{ Name = 'EmbedAPI';                  Display = 'EMBED API';                  Group = 'API'  }
    [ordered]@{ Name = 'ECS-KioskService';          Display = 'EMBED Kiosk Service';        Group = 'Core' }
    [ordered]@{ Name = 'EcsReportsService';         Display = 'EMBED Reports Service';      Group = 'Core' }
    [ordered]@{ Name = 'ECSInterface';              Display = 'EMBED Interface Service';    Group = 'Core' }
    [ordered]@{ Name = 'ECS-CenterEdgeGatewaySvc';  Display = 'CenterEdge Gateway';         Group = 'API'  }
    [ordered]@{ Name = 'Embed-ESP';                 Display = 'EMBED ESP Service';          Group = 'API'  }
    [ordered]@{ Name = 'MSSQLSERVER';               Display = 'SQL Server';                 Group = 'SQL'  }
    [ordered]@{ Name = 'SQLBrowser';                Display = 'SQL Browser';                Group = 'SQL'  }
    [ordered]@{ Name = 'FileZilla Server';          Display = 'FileZilla Server';           Group = 'FTP'  }
    [ordered]@{ Name = 'TeamViewer';                Display = 'TeamViewer';                 Group = 'Remote'; MonitorOnly = $true }
    [ordered]@{ Name = 'AnyDesk';                   Display = 'AnyDesk';                    Group = 'Remote'; MonitorOnly = $true }
)
# Runtime state
$script:HistoryList    = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$script:EventList      = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$script:PreviousStates = @{}
$script:ServiceRows    = @{}
$script:ServiceResourceMetrics = @{}
$script:PreviousProcessSamples = @{}
$script:NextServiceRefresh = [datetime]::MinValue
$script:DeviceSecs     = 60     # device check (Devices tab, saved)
$script:DeviceCountdown = 60
$script:SqlJob         = $null  # background SQL tab check
$script:SqlMaintenanceJob = $null
$script:SqlMaintenanceConfig = @{ LogicalLogName = 'ECS7_log'; ShrinkTargetMB = 150; GrowthMB = 64; BackupDirectory = 'E:\SQL\BACKUP' }
$script:LoginJob       = $null  # background Support Login job (SQL tab)
$script:SqlInfo        = $null
$script:LastSqlCheck   = [datetime]::MinValue
$script:SqlCheckHours  = 24
$script:BackupWarnDays = 1      # last full backup older than this = yellow
$script:BackupRedDays  = 7      # ...older than this = red
$script:ActiveFilter   = 'All'
$script:ServiceCache   = @{}
$script:DisabledServices = @{}   # services the user switched off (saved to config)
$script:AutoOff = @{}            # services auto-switched off, e.g. not installed (not saved, rechecked each scan)
$script:OfflineEvents = @{}      # service name -> timestamps of recent offline events (for email alerts)
$script:LastAlertSent = @{}      # service name -> when the last alert email went out
$script:ExpectedStops = @{}      # services stopped from this dashboard (not counted as offline events)
$script:ServiceRecovery = @{}
$script:ServiceRecoveryJobs = @{}
$script:RecoverySuppressed = @{}
$script:Devices = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]   # saved devices (Devices tab)
$script:DeviceScan = $null       # background device check in progress (runspace + handle)
$script:DiscoverScan = $null     # background network discovery in progress
$script:DiscResults = @()        # everything the last discovery found
$script:DiscList = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]   # what the Discover panel shows
$script:IgnoredHosts = @{}       # names / IPs the user chose to hide from discovery (saved)
$script:GuruSqlServer = 'localhost'   # SQL Server used to read the GURU reader IPs and for snapshot SQL checks
$script:AutoAddDiscovered = $true     # add newly discovered PCs to the Devices list automatically
$script:UpdateConfig = @{             # GitHub update settings (saved to config.json)
    Repo        = ''                  # owner/name
    Branch      = 'main'
    TokenEnc    = ''                  # optional, only for private repos (encrypted with Windows DPAPI)
    AutoCheck   = $true
    AutoInstall = $false
}
$script:UpdateScan = $null
$script:UpdateInfo = $null
$script:LastUpdateCheck = [datetime]::MinValue
$script:UpdateNotified = ''
$script:SmtpConfig = @{          # email alert settings (saved to config.json)
    Enabled         = $false
    Server          = ''
    Port            = 587
    UseSsl          = $true
    Username        = ''
    PasswordEnc     = ''         # encrypted with Windows DPAPI (this user, this machine)
    From            = ''
    To              = ''
    Threshold       = 3          # offline events...
    WindowMinutes   = 60         # ...within this many minutes triggers an email
    CooldownMinutes = 60         # minimum gap between emails for the same service
}
$script:DataRoot       = 'C:\Program Files (x86)\ECS7\Dashboard'   # snapshots + history logs
$script:EcsDir         = 'C:\Program Files (x86)\ECS7'             # scanned for EMBED versions and logs
$script:LogRoot        = Join-Path $script:EcsDir 'Logs'
$script:SnapshotRoot   = Join-Path $script:DataRoot 'Snapshots'
$script:HistoryDir     = Join-Path $script:DataRoot 'History'
$script:HistoryDays    = 3                                         # daily history CSVs older than this are deleted
$script:SnapshotConfig = @{ KeepCount = 5; MaxAgeDays = 14; StationLogs = 5 }       # saved to config.json
$script:SnapshotJob    = $null
# v2.23: SQL log reduction (saved to config.json)
$script:ShrinkConfig   = @{ TargetMB = 256; FullBackupMin = 30 }   # shrink only after a FULL backup this recent
$script:SsConfig       = @{ TypeOverride = 'Auto' }                       # station log type: Auto, Kiosk, RedPOS or RedPro (saved)
$script:RemoteJob      = $null
$script:RemoteList     = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$script:RemoteAdminJob = $null
$script:RemoteAdminList = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$script:RemoteAdminListHost = ''
$script:RemoteAdminListTransport = ''
$script:DbVerJob       = $null                                     # background database version check
$script:DbVer          = $null                                     # last result (shown in the header badge)
$script:LastDbVerCheck = [datetime]::MinValue
$script:DbVerMinutes   = 1440                                      # re-check every 24 hours (only changes after an update)
$script:SoftwareConfig = @{ StationRoot = 'C:\EMBED\Installers' }  # saved to config.json
$script:Packages       = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]   # Software tab packages (saved)
$script:SwJob          = $null
$script:SwLog          = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'   # progress lines from the software job
$script:SwTimeoutMin   = 30                                        # give up waiting on an installer after this long
$script:ApConfig       = @{ RangeStart = '10.10.8.2'; RangeEnd = '10.10.8.254'; PingSecs = 60; UnifiUrl = 'https://localhost:8443' }   # saved to config.json
$script:UnifiConfig    = @{ ApiKeyEnc = ''; CertificateOrigin = ''; CertificateSha256 = '' }
$script:ApList         = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]   # Access Points tab (known APs saved)
$script:ApJob          = $null
$script:ApCountdown    = 60
$script:ApScanned      = $false   # a full range scan has run this session
$script:TrayState      = ''
$script:TrayHIcon      = [IntPtr]::Zero
# Start order (stop runs in reverse). CONFIRM this matches EMBED's real dependencies.
$script:StartOrder = @('MSSQLSERVER','SQLBrowser','ECSGenSvc','ECSInterface','EcsReportsService','ECS-KioskService','EmbedAPI','Embed-ESP','ECS-CenterEdgeGatewaySvc')
if (-not ('Win32.NativeIcon' -as [type])) {
    Add-Type -Namespace Win32 -Name NativeIcon -MemberDefinition '[DllImport("user32.dll")] public static extern bool DestroyIcon(System.IntPtr hIcon);'
}
# ------------------------------------------------------------
# CONFIG FILE FUNCTIONS
# ------------------------------------------------------------
function Test-Skipped([string]$Name) {
    return ($script:DisabledServices.ContainsKey($Name) -or $script:AutoOff.ContainsKey($Name))
}
function Format-Countdown([int]$Secs) {
    if ($Secs -ge 60) { "{0}m {1}s" -f [int][math]::Floor($Secs / 60), ($Secs % 60) }
    else              { "{0}s" -f $Secs }
}
function Load-Config {
    $path = "C:\Program Files (x86)\ECS7\config.json"
    if (Test-Path $path) {
        try {
            return (Get-Content $path -Raw | ConvertFrom-Json)
        } catch {
            return [PSCustomObject]@{}
        }
    } else {
        return [PSCustomObject]@{}
    }
}
function Save-Config {
    param([switch]$ThrowOnError)
    $path = "C:\Program Files (x86)\ECS7\config.json"
    try {
        $dir = Split-Path $path -Parent
        if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        @{
            DeviceSeconds    = $script:DeviceSecs
            AccessPoints     = @{
                RangeStart = $script:ApConfig['RangeStart']; RangeEnd = $script:ApConfig['RangeEnd']
                PingSecs   = $script:ApConfig['PingSecs'];   UnifiUrl = $script:ApConfig['UnifiUrl']
                Known      = @($script:ApList | ForEach-Object { @{ Ip = $_.Ip; Name = $_.Name; LastSeen = $_.LastSeen } })
            }
            DisabledServices = @($script:DisabledServices.Keys)
            Smtp             = $script:SmtpConfig
            Unifi            = $script:UnifiConfig
            IgnoredHosts     = @($script:IgnoredHosts.Keys)
            AutoAddDiscovered = [bool]$script:AutoAddDiscovered
            Update           = $script:UpdateConfig
            SqlServer        = $script:GuruSqlServer
            SqlMaintenance   = $script:SqlMaintenanceConfig
            Snapshot         = $script:SnapshotConfig
            Shrink           = $script:ShrinkConfig

            StationType      = [string]$script:SsConfig['TypeOverride']
            Software         = @{
                StationRoot = $script:SoftwareConfig['StationRoot']
                Packages    = @($script:Packages | ForEach-Object { @{ Name = $_.Name; Installer = $_.Installer; WholeFolder = [bool]$_.WholeFolder; Args = $_.Args } })
            }
            Devices          = @($script:Devices | ForEach-Object {
                @{ Name = $_.Name; LastKnownIP = $_.LastKnownIP; LastSeen = $_.LastSeen }
            })
        } | ConvertTo-Json -Depth 5 | Set-Content $path -Encoding UTF8
    } catch {
        $statusBar.Text = "Config save failed: $($_.Exception.Message)"
        if ($ThrowOnError) { throw }
    }
}
# ------------------------------------------------------------
# XAML
# ------------------------------------------------------------
[xml]$XAML = @"
<Window
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    Title="EMBED Services Dashboard v$($script:AppVersion)"
    Width="1120" Height="820"
    MinWidth="860" MinHeight="520"
    WindowStartupLocation="CenterScreen"
    Background="#1E1E2E"
    Foreground="#CDD6F4"
    FontFamily="Segoe UI"
    FontSize="13">
  <Window.Resources>
    <SolidColorBrush x:Key="BgBase"       Color="#1E1E2E"/>
    <SolidColorBrush x:Key="BgMantle"     Color="#181825"/>
    <SolidColorBrush x:Key="BgCrust"      Color="#11111B"/>
    <SolidColorBrush x:Key="BgCard"       Color="#313244"/>
    <SolidColorBrush x:Key="BgSurface1"   Color="#45475A"/>
    <SolidColorBrush x:Key="TxtBase"      Color="#CDD6F4"/>
    <SolidColorBrush x:Key="TxtMuted"     Color="#6C7086"/>
    <SolidColorBrush x:Key="AccentPurple" Color="#CBA6F7"/>
    <SolidColorBrush x:Key="AccentBlue"   Color="#89B4FA"/>
    <SolidColorBrush x:Key="Green"        Color="#A6E3A1"/>
    <SolidColorBrush x:Key="Red"          Color="#F38BA8"/>
    <SolidColorBrush x:Key="Yellow"       Color="#F9E2AF"/>
    <SolidColorBrush x:Key="Orange"       Color="#FAB387"/>
    <Style x:Key="BtnBase" TargetType="Button">
      <Setter Property="Foreground"          Value="#CDD6F4"/>
      <Setter Property="Background"          Value="#45475A"/>
      <Setter Property="BorderThickness"     Value="0"/>
      <Setter Property="Padding"             Value="12,5"/>
      <Setter Property="Cursor"              Value="Hand"/>
      <Setter Property="FontSize"            Value="12"/>
      <Setter Property="SnapsToDevicePixels" Value="True"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="bd"
                    Background="{TemplateBinding Background}"
                    CornerRadius="5"
                    Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter TargetName="bd" Property="Opacity" Value="0.80"/>
              </Trigger>
              <Trigger Property="IsPressed" Value="True">
                <Setter TargetName="bd" Property="Opacity" Value="0.60"/>
              </Trigger>
              <Trigger Property="IsEnabled" Value="False">
                <Setter TargetName="bd" Property="Opacity" Value="0.35"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="BtnGreen"  TargetType="Button" BasedOn="{StaticResource BtnBase}">
      <Setter Property="Background" Value="#3AA6E3A1"/>
      <Setter Property="Foreground" Value="#A6E3A1"/>
    </Style>
    <Style x:Key="BtnRed"    TargetType="Button" BasedOn="{StaticResource BtnBase}">
      <Setter Property="Background" Value="#3AF38BA8"/>
      <Setter Property="Foreground" Value="#F38BA8"/>
    </Style>
    <Style x:Key="BtnYellow" TargetType="Button" BasedOn="{StaticResource BtnBase}">
      <Setter Property="Background" Value="#3AF9E2AF"/>
      <Setter Property="Foreground" Value="#F9E2AF"/>
    </Style>
    <Style x:Key="BtnBlue"   TargetType="Button" BasedOn="{StaticResource BtnBase}">
      <Setter Property="Background" Value="#3A89B4FA"/>
      <Setter Property="Foreground" Value="#89B4FA"/>
    </Style>
    <Style x:Key="BtnPurple" TargetType="Button" BasedOn="{StaticResource BtnBase}">
      <Setter Property="Background" Value="#3ACBA6F7"/>
      <Setter Property="Foreground" Value="#CBA6F7"/>
    </Style>
    <Style x:Key="SwitchToggle" TargetType="CheckBox">
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="VerticalAlignment" Value="Center"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="CheckBox">
            <Border x:Name="track" Width="38" Height="20" CornerRadius="10" Background="#45475A">
              <Ellipse x:Name="thumb" Width="14" Height="14" Fill="#CDD6F4"
                       HorizontalAlignment="Left" Margin="3,0,0,0"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsChecked" Value="True">
                <Setter TargetName="track" Property="Background" Value="#A6E3A1"/>
                <Setter TargetName="thumb" Property="HorizontalAlignment" Value="Right"/>
                <Setter TargetName="thumb" Property="Margin" Value="0,0,3,0"/>
                <Setter TargetName="thumb" Property="Fill" Value="#1E1E2E"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="TabControl">
      <Setter Property="Background"      Value="#1E1E2E"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Padding"         Value="0"/>
    </Style>
    <Style TargetType="TabItem">
      <Setter Property="Foreground"      Value="#6C7086"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Padding"         Value="20,9"/>
      <Setter Property="FontSize"        Value="13"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TabItem">
            <Border x:Name="bd"
                    Background="#181825"
                    BorderThickness="0,0,0,2"
                    BorderBrush="Transparent"
                    Padding="{TemplateBinding Padding}">
              <ContentPresenter ContentSource="Header"
                                HorizontalAlignment="Center"
                                VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsSelected" Value="True">
                <Setter TargetName="bd" Property="Background"  Value="#1E1E2E"/>
                <Setter TargetName="bd" Property="BorderBrush" Value="#CBA6F7"/>
                <Setter Property="Foreground"                   Value="#CBA6F7"/>
              </Trigger>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter Property="Foreground" Value="#CDD6F4"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="SubTabItem" TargetType="TabItem">
      <Setter Property="Foreground"      Value="#6C7086"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Padding"         Value="14,5"/>
      <Setter Property="FontSize"        Value="12"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TabItem">
            <Border x:Name="sbd"
                    Background="#1E1E2E"
                    BorderThickness="0,0,0,2"
                    BorderBrush="#313244"
                    Padding="{TemplateBinding Padding}">
              <ContentPresenter ContentSource="Header"
                                HorizontalAlignment="Center"
                                VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsSelected" Value="True">
                <Setter TargetName="sbd" Property="BorderBrush" Value="#89B4FA"/>
                <Setter Property="Foreground" Value="#89B4FA"/>
              </Trigger>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter Property="Foreground" Value="#CDD6F4"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="TextBox">
      <Setter Property="Background"      Value="#181825"/>
      <Setter Property="Foreground"      Value="#CDD6F4"/>
      <Setter Property="CaretBrush"      Value="#CDD6F4"/>
      <Setter Property="BorderBrush"     Value="#45475A"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="Padding"         Value="6,4"/>
    </Style>
    <Style TargetType="PasswordBox">
      <Setter Property="Background"      Value="#181825"/>
      <Setter Property="Foreground"      Value="#CDD6F4"/>
      <Setter Property="CaretBrush"      Value="#CDD6F4"/>
      <Setter Property="BorderBrush"     Value="#45475A"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="Padding"         Value="6,4"/>
    </Style>
    <Style TargetType="ScrollBar">
      <Setter Property="Background" Value="#313244"/>
      <Setter Property="Width"      Value="5"/>
    </Style>
    <Style TargetType="DataGrid">
      <Setter Property="Background"               Value="Transparent"/>
      <Setter Property="Foreground"               Value="#CDD6F4"/>
      <Setter Property="BorderThickness"          Value="0"/>
      <Setter Property="GridLinesVisibility"      Value="Horizontal"/>
      <Setter Property="HorizontalGridLinesBrush" Value="#313244"/>
      <Setter Property="RowBackground"            Value="Transparent"/>
      <Setter Property="AlternatingRowBackground" Value="#22FFFFFF"/>
      <Setter Property="ColumnHeaderHeight"       Value="34"/>
      <Setter Property="AutoGenerateColumns"      Value="False"/>
      <Setter Property="IsReadOnly"               Value="True"/>
      <Setter Property="SelectionMode"            Value="Single"/>
      <Setter Property="SelectionUnit"            Value="FullRow"/>
      <Setter Property="CanUserResizeRows"        Value="False"/>
      <Setter Property="CanUserReorderColumns"    Value="False"/>
      <Setter Property="HeadersVisibility"        Value="Column"/>
    </Style>
    <Style TargetType="DataGridColumnHeader">
      <Setter Property="Background"      Value="#181825"/>
      <Setter Property="Foreground"      Value="#CBA6F7"/>
      <Setter Property="FontWeight"      Value="SemiBold"/>
      <Setter Property="Padding"         Value="12,0"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Height"          Value="34"/>
    </Style>
    <Style TargetType="DataGridRow">
      <Setter Property="Background" Value="Transparent"/>
      <Style.Triggers>
        <Trigger Property="IsSelected"  Value="True">
          <Setter Property="Background" Value="#45475A"/>
        </Trigger>
        <Trigger Property="IsMouseOver" Value="True">
          <Setter Property="Background" Value="#313244"/>
        </Trigger>
      </Style.Triggers>
    </Style>
    <Style TargetType="DataGridCell">
      <Setter Property="Padding"         Value="0"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="Background"      Value="Transparent"/>
      <Setter Property="Foreground"      Value="#CDD6F4"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="DataGridCell">
            <Border Padding="12,6" Background="{TemplateBinding Background}">
              <ContentPresenter VerticalAlignment="Center"/>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
      <Style.Triggers>
        <Trigger Property="IsSelected" Value="True">
          <Setter Property="Background" Value="Transparent"/>
          <Setter Property="Foreground" Value="#CDD6F4"/>
        </Trigger>
      </Style.Triggers>
    </Style>
  </Window.Resources>
  <Grid>
    <Grid.RowDefinitions>
      <RowDefinition Height="54"/>
      <RowDefinition Height="*"/>
      <RowDefinition Height="30"/>
    </Grid.RowDefinitions>
    <!-- HEADER -->
    <Border Grid.Row="0" Background="#181825">
      <Grid Margin="16,0">
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width="Auto"/>
          <ColumnDefinition Width="*"/>
          <ColumnDefinition Width="Auto"/>
        </Grid.ColumnDefinitions>
        <StackPanel Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center">
          <Ellipse Width="10" Height="10" Fill="#CBA6F7" Margin="0,0,8,0"/>
          <TextBlock Text="EMBED" FontSize="17" FontWeight="Bold"
                     Foreground="#CBA6F7" VerticalAlignment="Center"/>
          <TextBlock Text=" Services Dashboard" FontSize="17" FontWeight="Light"
                     Foreground="#CDD6F4" VerticalAlignment="Center"/>
        </StackPanel>
        <StackPanel Grid.Column="1" Orientation="Horizontal"
                    HorizontalAlignment="Center" VerticalAlignment="Center">
          <Border x:Name="dbBadge" Background="#30CBA6F7" CornerRadius="12" Padding="12,4" Margin="0,0,10,0"
                  VerticalAlignment="Center" Cursor="Hand" ToolTip="Checking database version...">
            <StackPanel Orientation="Horizontal">
              <TextBlock Text="DB " Foreground="#6C7086" FontSize="12" VerticalAlignment="Center"/>
              <TextBlock x:Name="txtDbVer" Text="checking..." Foreground="#CBA6F7" FontSize="13" FontWeight="Bold" VerticalAlignment="Center"/>
            </StackPanel>
          </Border>
          <Border x:Name="adminBadge" Background="#30A6E3A1" CornerRadius="12"
                  Padding="12,4" Margin="0,0,10,0" Visibility="Collapsed">
            <TextBlock Text="Administrator" Foreground="#A6E3A1" FontSize="12"/>
          </Border>
          <Border x:Name="nonAdminBadge" Background="#30F9E2AF" CornerRadius="12"
                  Padding="12,4" Visibility="Collapsed">
            <TextBlock Text="Read-Only Mode" Foreground="#F9E2AF" FontSize="12"/>
          </Border>
        </StackPanel>
        <StackPanel Grid.Column="2" Orientation="Horizontal" VerticalAlignment="Center">
          <Button x:Name="btnRefresh"      Content="↻  Refresh"       Style="{StaticResource BtnBase}"   Margin="0,0,6,0"/>
          <Button x:Name="btnClearHistory" Content="🗑  Clear History" Style="{StaticResource BtnBase}"/>
        </StackPanel>
      </Grid>
    </Border>
    <!-- TABS -->
    <TabControl Grid.Row="1" x:Name="MainTabs">
      <!-- Services (History and Summary are sub-tabs) -->
      <TabItem Header="  Services  ">
        <TabControl x:Name="ServiceSubTabs">
          <TabItem Header="Services" Style="{StaticResource SubTabItem}">
            <Grid Background="#1E1E2E">
              <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
              </Grid.RowDefinitions>
              <Border Grid.Row="0" Background="#181825" Padding="14,8">
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="Auto"/>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                  </Grid.ColumnDefinitions>
                  <StackPanel Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center">
                    <TextBlock Text="Group:" Foreground="#6C7086"
                               VerticalAlignment="Center" Margin="0,0,8,0"/>
                    <Button x:Name="btnFilterAll"    Content="All"    Style="{StaticResource BtnPurple}" Margin="0,0,4,0"/>
                    <Button x:Name="btnFilterApi"    Content="API"    Style="{StaticResource BtnBase}"   Margin="0,0,4,0"/>
                    <Button x:Name="btnFilterCore"   Content="Core"   Style="{StaticResource BtnBase}"   Margin="0,0,4,0"/>
                    <Button x:Name="btnFilterSQL"    Content="SQL"    Style="{StaticResource BtnBase}"   Margin="0,0,4,0"/>
                    <Button x:Name="btnFilterRemote" Content="Remote" Style="{StaticResource BtnBase}"/>
                  </StackPanel>
                  <StackPanel Grid.Column="2" Orientation="Horizontal" VerticalAlignment="Center">
                    <Button x:Name="btnStartAll"   Content="▶  Start All"   Style="{StaticResource BtnGreen}"  Margin="0,0,6,0"/>
                    <Button x:Name="btnStopAll"    Content="■  Stop All"    Style="{StaticResource BtnRed}"    Margin="0,0,6,0"/>
                    <Button x:Name="btnRestartAll" Content="↺  Restart All" Style="{StaticResource BtnYellow}"/>
                  </StackPanel>
                </Grid>
              </Border>
              <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
                <StackPanel x:Name="ServicePanel" Margin="12,10,12,10"/>
              </ScrollViewer>
            </Grid>
          </TabItem>
          <TabItem Header="History" Style="{StaticResource SubTabItem}">
            <Grid Background="#1E1E2E">
              <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
              </Grid.RowDefinitions>
              <Border Grid.Row="0" Background="#181825" Padding="16,9">
                <TextBlock Foreground="#6C7086" FontSize="12"
                           Text="Timestamped log of every service state change — most recent first"/>
              </Border>
              <DataGrid x:Name="HistoryGrid" Grid.Row="1" Margin="12,8,12,8"
                        ItemsSource="{Binding}">
                <DataGrid.Columns>
                  <DataGridTextColumn Header="Time"    Binding="{Binding Time}"        Width="155"/>
                  <DataGridTextColumn Header="Service" Binding="{Binding ServiceName}" Width="*"/>
                  <DataGridTextColumn Header="Group"   Binding="{Binding Group}"       Width="80"/>
                  <DataGridTextColumn Header="Was"     Binding="{Binding OldStatus}"   Width="110"/>
                  <DataGridTextColumn Header="Now"     Binding="{Binding NewStatus}"   Width="110"/>
                  <DataGridTextColumn Header="Note"    Binding="{Binding Note}"        Width="200"/>
                </DataGrid.Columns>
              </DataGrid>
            </Grid>
          </TabItem>
                    <TabItem x:Name="tabEvents" Header="Events" Style="{StaticResource SubTabItem}">
                        <Grid Background="#1E1E2E">
                            <Grid.RowDefinitions>
                                <RowDefinition Height="Auto"/>
                                <RowDefinition Height="*"/>
                            </Grid.RowDefinitions>
                            <Border Grid.Row="0" Background="#181825" Padding="16,9">
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="*"/>
                                        <ColumnDefinition Width="Auto"/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock Grid.Column="0" Foreground="#6C7086" FontSize="12"
                                                         VerticalAlignment="Center"
                                                         Text="Windows Event Viewer entries related to monitored services"/>
                                    <StackPanel Grid.Column="1" Orientation="Horizontal">
                                        <CheckBox x:Name="chkEventInformation" Content="Information" IsChecked="True"
                                                  Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"
                                                  ToolTip="Show Information-level events"/>
                                        <CheckBox x:Name="chkEventWarning" Content="Warning" IsChecked="True"
                                                  Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"
                                                  ToolTip="Show Warning-level events"/>
                                        <CheckBox x:Name="chkEventError" Content="Error" IsChecked="True"
                                                  Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"
                                                  ToolTip="Show Error-level events"/>
                                        <CheckBox x:Name="chkEventCritical" Content="Critical" IsChecked="True"
                                                  Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,10,0"
                                                  ToolTip="Show Critical-level events"/>
                                        <Button x:Name="btnRefreshEvents" Content="Refresh Events"
                                                        Style="{StaticResource BtnBase}" Margin="0,0,6,0"/>
                                        <Button x:Name="btnClearEvents" Content="Clear View"
                                                        Style="{StaticResource BtnBase}"/>
                                    </StackPanel>
                                </Grid>
                            </Border>
                            <DataGrid x:Name="EventsGrid" Grid.Row="1" Margin="12,8,12,8"
                                                ItemsSource="{Binding}">
                                <DataGrid.Columns>
                                    <DataGridTextColumn Header="Time" Binding="{Binding Time}" Width="155"/>
                                    <DataGridTextColumn Header="Level" Binding="{Binding Level}" Width="90"/>
                                    <DataGridTextColumn Header="Event ID" Binding="{Binding EventId}" Width="90"/>
                                    <DataGridTextColumn Header="Source" Binding="{Binding Source}" Width="170"/>
                                    <DataGridTextColumn Header="Service" Binding="{Binding Service}" Width="160"/>
                                    <DataGridTextColumn Header="Message" Binding="{Binding Message}" Width="*"/>
                                </DataGrid.Columns>
                            </DataGrid>
                        </Grid>
                    </TabItem>
          <TabItem Header="Summary" Style="{StaticResource SubTabItem}">
            <ScrollViewer Background="#1E1E2E" VerticalScrollBarVisibility="Auto">
              <StackPanel Margin="20,16,20,20">
                <Grid Margin="0,0,0,14">
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
                  </Grid.ColumnDefinitions>
                  <Border Grid.Column="0" Background="#313244" CornerRadius="8" Padding="16" Margin="0,0,8,0">
                    <StackPanel>
                      <TextBlock Text="RUNNING"  Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="statRunning" Text="—" Foreground="#A6E3A1" FontSize="38" FontWeight="Bold"/>
                      <TextBlock Text="services" Foreground="#6C7086" FontSize="10"/>
                    </StackPanel>
                  </Border>
                  <Border Grid.Column="1" Background="#313244" CornerRadius="8" Padding="16" Margin="0,0,8,0">
                    <StackPanel>
                      <TextBlock Text="STOPPED"  Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="statStopped" Text="—" Foreground="#F38BA8" FontSize="38" FontWeight="Bold"/>
                      <TextBlock Text="services" Foreground="#6C7086" FontSize="10"/>
                    </StackPanel>
                  </Border>
                  <Border Grid.Column="2" Background="#313244" CornerRadius="8" Padding="16" Margin="0,0,8,0">
                    <StackPanel>
                      <TextBlock Text="OTHER"    Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="statOther" Text="—" Foreground="#F9E2AF" FontSize="38" FontWeight="Bold"/>
                      <TextBlock Text="services" Foreground="#6C7086" FontSize="10"/>
                    </StackPanel>
                  </Border>
                  <Border Grid.Column="3" Background="#313244" CornerRadius="8" Padding="16">
                    <StackPanel>
                      <TextBlock Text="EVENTS"   Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="statEvents" Text="—" Foreground="#CBA6F7" FontSize="38" FontWeight="Bold"/>
                      <TextBlock Text="logged"   Foreground="#6C7086" FontSize="10"/>
                    </StackPanel>
                  </Border>
                </Grid>
                <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,14">
                  <StackPanel>
                    <TextBlock Text="GROUP HEALTH" Foreground="#CBA6F7" FontSize="11"
                               FontWeight="SemiBold" Margin="0,0,0,12"/>
                    <ItemsControl x:Name="GroupHealthPanel"/>
                  </StackPanel>
                </Border>
                <Border Background="#313244" CornerRadius="8" Padding="18">
                  <StackPanel>
                    <TextBlock Text="LAST SCAN" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                    <TextBlock x:Name="statLastScan" Text="—"
                               Foreground="#CDD6F4" FontSize="14" Margin="0,5,0,0"/>
                  </StackPanel>
                </Border>
              </StackPanel>
            </ScrollViewer>
          </TabItem>
        </TabControl>
      </TabItem>
      <!-- SQL -->
      <TabItem Header="  SQL  " x:Name="tabSql">
        <Grid Background="#1E1E2E">
          <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
          </Grid.RowDefinitions>
          <Border Grid.Row="0" Background="#181825" Padding="16,9">
            <Grid>
              <TextBlock x:Name="txtSqlStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap" Margin="0,0,200,0"
                         Text="EMBED database status. Refreshes when you open this tab and every 24 hours. Support Login and log file maintenance modify the database."/>
              <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                <Button x:Name="btnSqlCopy"    Content="Copy"       Style="{StaticResource BtnBase}" Margin="0,0,6,0" ToolTip="Copy everything on this tab for a ticket"/>
                <Button x:Name="btnSqlRefresh" Content="↻  Refresh" Style="{StaticResource BtnBlue}"/>
              </StackPanel>
            </Grid>
          </Border>
          <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
            <StackPanel Margin="16,12,16,16">
              <!-- Support login (the only part of this tab that writes to SQL) -->
              <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,12">
                <StackPanel>
                  <TextBlock Text="SUPPORT LOGIN" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,4"/>
                  <TextBlock Foreground="#6C7086" FontSize="12" TextWrapping="Wrap" Margin="0,0,0,10"
                             Text="Adds your EMBED support login to this site (user type 1 = support), or resets its password and un-deletes it if it already exists. Paste your own password hash - it is never saved or logged."/>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width="120"/>
                      <ColumnDefinition Width="*"/>
                    </Grid.ColumnDefinitions>
                    <Grid.RowDefinitions>
                      <RowDefinition Height="Auto"/>
                      <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>
                    <TextBlock Grid.Row="0" Grid.Column="0" Text="User name" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,8"/>
                    <StackPanel Grid.Row="0" Grid.Column="1" Orientation="Horizontal" Margin="0,0,0,8">
                      <Border Background="#45475A" CornerRadius="4,0,0,4" Padding="10,0">
                        <TextBlock x:Name="txtLoginPrefix" Text="EMBED" Foreground="#CDD6F4" FontWeight="SemiBold" VerticalAlignment="Center"/>
                      </Border>
                      <TextBox x:Name="txtLoginUser" Width="220" ToolTip="Type the rest of your user name, e.g. ZachT (EMBED is added for you)"/>
                    </StackPanel>
                    <TextBlock Grid.Row="1" Grid.Column="0" Text="Password hash" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,8"/>
                    <PasswordBox x:Name="pwdLoginHash" Grid.Row="1" Grid.Column="1" Width="280" HorizontalAlignment="Left" Margin="0,0,0,8"
                                 ToolTip="Your 32-character password hash (letters A-F and numbers)"/>
                  </Grid>
                  <StackPanel Orientation="Horizontal" Margin="0,2,0,0">
                    <Button x:Name="btnLoginCheck" Content="Check User"          Style="{StaticResource BtnBlue}"   Margin="0,0,6,0" ToolTip="Read-only: shows whether this user exists here"/>
                    <Button x:Name="btnLoginApply" Content="Add / Reset Login"   Style="{StaticResource BtnYellow}" ToolTip="Writes to the database - asks first"/>
                  </StackPanel>
                  <TextBlock x:Name="txtLoginStatus" Foreground="#6C7086" FontSize="12" TextWrapping="Wrap" Margin="0,10,0,0"/>
                </StackPanel>
              </Border>
              <!-- Database version -->
              <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,12">
                <StackPanel>
                  <TextBlock Text="DATABASE FULL VERSION" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtSqlDbFull" Text="—" Foreground="#CBA6F7" FontSize="30" FontWeight="Bold" Margin="0,2,0,2"/>
                  <TextBlock x:Name="txtSqlDbSub" Foreground="#6C7086" FontSize="12" TextWrapping="Wrap"/>
                </StackPanel>
              </Border>
              <!-- Backups -->
              <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,12">
                <StackPanel>
                  <TextBlock Text="LAST BACKUPS" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,10"/>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width="Auto"/>
                      <ColumnDefinition Width="130"/>
                      <ColumnDefinition Width="*"/>
                    </Grid.ColumnDefinitions>
                    <Grid.RowDefinitions>
                      <RowDefinition Height="Auto"/>
                      <RowDefinition Height="Auto"/>
                      <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>
                    <Ellipse x:Name="dotBkFull" Grid.Row="0" Grid.Column="0" Width="10" Height="10" Fill="#6C7086" Margin="0,0,10,8" VerticalAlignment="Center"/>
                    <TextBlock Grid.Row="0" Grid.Column="1" Text="Full" Foreground="#CDD6F4" Margin="0,0,0,8" VerticalAlignment="Center"/>
                    <TextBlock x:Name="txtBkFull" Grid.Row="0" Grid.Column="2" Text="—" Foreground="#CDD6F4" FontWeight="SemiBold" Margin="0,0,0,8" TextWrapping="Wrap"/>
                    <Ellipse x:Name="dotBkDiff" Grid.Row="1" Grid.Column="0" Width="10" Height="10" Fill="#6C7086" Margin="0,0,10,8" VerticalAlignment="Center"/>
                    <TextBlock Grid.Row="1" Grid.Column="1" Text="Differential" Foreground="#CDD6F4" Margin="0,0,0,8" VerticalAlignment="Center"/>
                    <TextBlock x:Name="txtBkDiff" Grid.Row="1" Grid.Column="2" Text="—" Foreground="#CDD6F4" Margin="0,0,0,8" TextWrapping="Wrap"/>
                    <Ellipse x:Name="dotBkLog" Grid.Row="2" Grid.Column="0" Width="10" Height="10" Fill="#6C7086" Margin="0,0,10,8" VerticalAlignment="Center"/>
                    <TextBlock Grid.Row="2" Grid.Column="1" Text="Transaction log" Foreground="#CDD6F4" Margin="0,0,0,8" VerticalAlignment="Center"/>
                    <TextBlock x:Name="txtBkLog" Grid.Row="2" Grid.Column="2" Text="—" Foreground="#CDD6F4" Margin="0,0,0,8" TextWrapping="Wrap"/>
                  </Grid>
                  <Border Height="1" Background="#45475A" Margin="0,4,0,10"/>
                  <TextBlock Text="LAST BACKUP SAVED TO" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtBkPath" Text="—" Foreground="#CDD6F4" FontFamily="Consolas" FontSize="12" TextWrapping="Wrap" Margin="0,2,0,8"/>
                  <TextBlock Text="SQL DEFAULT BACKUP FOLDER" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtBkDefault" Text="—" Foreground="#CDD6F4" FontFamily="Consolas" FontSize="12" TextWrapping="Wrap" Margin="0,2,0,10"/>
                  <StackPanel Orientation="Horizontal">
                    <Button x:Name="btnBkOpenLast"    Content="Open Last Backup Folder" Style="{StaticResource BtnBlue}" Margin="0,0,6,0"/>
                    <Button x:Name="btnBkOpenDefault" Content="Open Default Folder"     Style="{StaticResource BtnBase}"/>
                  </StackPanel>
                </StackPanel>
              </Border>
              <!-- Files -->
              <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,12">
                <StackPanel>
                  <TextBlock Text="DATABASE FILES" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,10"/>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition/>
                      <ColumnDefinition/>
                      <ColumnDefinition/>
                    </Grid.ColumnDefinitions>
                    <StackPanel Grid.Column="0" Margin="0,0,12,0">
                      <TextBlock Text="LOG FILE SIZE" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="txtSqlLogSize" Text="—" Foreground="#CDD6F4" FontSize="22" FontWeight="Bold"/>
                      <TextBlock x:Name="txtSqlLogUsed" Foreground="#6C7086" FontSize="11" TextWrapping="Wrap"/>
                    </StackPanel>
                    <StackPanel Grid.Column="1" Margin="0,0,12,0">
                      <TextBlock Text="DATA FILE SIZE" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="txtSqlDataSize" Text="—" Foreground="#CDD6F4" FontSize="22" FontWeight="Bold"/>
                      <TextBlock x:Name="txtSqlDataUsed" Foreground="#6C7086" FontSize="11" TextWrapping="Wrap"/>
                    </StackPanel>
                    <StackPanel Grid.Column="2">
                      <TextBlock Text="RECOVERY MODEL" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                      <TextBlock x:Name="txtSqlRecovery" Text="—" Foreground="#CDD6F4" FontSize="22" FontWeight="Bold"/>
                      <TextBlock x:Name="txtSqlLogWait" Foreground="#6C7086" FontSize="11" TextWrapping="Wrap"/>
                    </StackPanel>
                  </Grid>
                  <TextBlock x:Name="txtSqlFileWarn" Foreground="#F9E2AF" FontSize="12" TextWrapping="Wrap" Margin="0,10,0,0" Visibility="Collapsed"/>
                  <TextBlock x:Name="txtSqlFiles" Foreground="#6C7086" FontFamily="Consolas" FontSize="11" TextWrapping="Wrap" Margin="0,10,0,0"/>
                                    <Border Height="1" Background="#45475A" Margin="0,12,0,10"/>
                                    <TextBlock Text="LOG FILE MAINTENANCE" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,6"/>
                                    <TextBlock x:Name="txtSqlMaintenancePlan" Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,8"/>
                                    <Grid>
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width="Auto"/>
                                            <ColumnDefinition Width="*"/>
                                        </Grid.ColumnDefinitions>
                                        <Button x:Name="btnSqlMaintenance" Grid.Column="0" Content="Backup + Shrink Log" Style="{StaticResource BtnYellow}" Margin="0,0,10,0" ToolTip="Back up and shrink the ECS7 transaction log, then set and verify file growth limits."/>
                                        <TextBlock x:Name="txtSqlMaintenanceStatus" Grid.Column="1" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"/>
                                    </Grid>
                </StackPanel>
              </Border>
              <!-- SQL Server -->
              <Border Background="#313244" CornerRadius="8" Padding="18">
                <StackPanel>
                  <TextBlock Text="SQL SERVER" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,10"/>
                  <TextBlock x:Name="txtSqlEdition" Text="—" Foreground="#CDD6F4" FontSize="14" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtSqlBuild"   Foreground="#6C7086" FontSize="12" Margin="0,2,0,0"/>
                  <TextBlock x:Name="txtSqlUptime"  Foreground="#6C7086" FontSize="12" Margin="0,2,0,0"/>
                </StackPanel>
              </Border>
            </StackPanel>
          </ScrollViewer>
        </Grid>
      </TabItem>
            <!-- EMBED program logs -->
            <TabItem Header="  Server Logs  " x:Name="tabLogs">
                <Grid Background="#1E1E2E">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                    </Grid.RowDefinitions>
                    <Border Grid.Row="0" Background="#181825" Padding="16,9">
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="*"/>
                                <ColumnDefinition Width="Auto"/>
                            </Grid.ColumnDefinitions>
                            <TextBlock x:Name="txtLogStatus" Grid.Column="0" Foreground="#6C7086" FontSize="12"
                                                 VerticalAlignment="Center" TextWrapping="Wrap" Margin="0,0,12,0"
                                                 Text="Log files from the last 5 days load from C:\Program Files (x86)\ECS7\Logs when this tab opens."/>
                            <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center">
                                <ComboBox x:Name="cmbLogSeverity" Width="130" SelectedIndex="0" Margin="0,0,6,0"
                                          ToolTip="Show all lines, errors, warnings, or both">
                                    <ComboBoxItem Content="All levels" Tag="All"/>
                                    <ComboBoxItem Content="Errors" Tag="Error"/>
                                    <ComboBoxItem Content="Warnings" Tag="Warning"/>
                                    <ComboBoxItem Content="Errors + warnings" Tag="ErrorWarning"/>
                                </ComboBox>
                                <ComboBox x:Name="cmbLogTime" Width="125" SelectedIndex="0" Margin="0,0,6,0"
                                          ToolTip="Filter by detected timestamps; lines without timestamps are hidden when a range is selected">
                                    <ComboBoxItem Content="Any time" Tag="All"/>
                                    <ComboBoxItem Content="Last hour" Tag="Hour"/>
                                    <ComboBoxItem Content="Last 24 hours" Tag="Day"/>
                                    <ComboBoxItem Content="Today" Tag="Today"/>
                                </ComboBox>
                                <TextBox x:Name="txtLogSearch" Width="190" Margin="0,0,6,0"
                                                 ToolTip="Find text in the selected log's displayed tail"/>
                                <Button x:Name="btnLogFind" Content="Find Next" Style="{StaticResource BtnBase}" Margin="0,0,6,0"/>
                                <Button x:Name="btnLogRefresh" Content="↻  Refresh" Style="{StaticResource BtnBlue}"/>
                            </StackPanel>
                        </Grid>
                    </Border>
                    <TabControl x:Name="LogProgramTabs" Grid.Row="1"/>
                </Grid>
            </TabItem>
        <!-- Readers -->
        <TabItem Header="  Readers  " x:Name="tabReaders">
          <Grid Background="#1E1E2E">
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#181825" Padding="16,9">
              <Grid>
                <TextBlock x:Name="txtRdStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap" Margin="0,0,200,0"
                           Text="Read-only list of swiper and reader units from the EMBED database. Loads when you open this tab."/>
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                  <Button x:Name="btnRdCopy"    Content="Copy"       Style="{StaticResource BtnBase}" Margin="0,0,6,0" ToolTip="Copy the counts and the list shown below (tab-separated, pastes into Excel)"/>
                  <Button x:Name="btnRdRefresh" Content="↻  Refresh" Style="{StaticResource BtnBlue}"/>
                </StackPanel>
              </Grid>
            </Border>
            <!-- Counts -->
            <Grid Grid.Row="1" Margin="12,12,12,4">
              <Grid.ColumnDefinitions>
                <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
              </Grid.ColumnDefinitions>
              <Border Grid.Column="0" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
                <StackPanel>
                  <TextBlock Text="SWIPER UNITS" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtRdSwipers" Text="—" Foreground="#CBA6F7" FontSize="28" FontWeight="Bold"/>
                  <TextBlock x:Name="txtRdSwipersSub" Foreground="#6C7086" FontSize="10"/>
                </StackPanel>
              </Border>
              <Border Grid.Column="1" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
                <StackPanel>
                  <TextBlock Text="READER UNITS" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtRdReaders" Text="—" Foreground="#89B4FA" FontSize="28" FontWeight="Bold"/>
                  <TextBlock x:Name="txtRdReadersSub" Foreground="#6C7086" FontSize="10"/>
                </StackPanel>
              </Border>
              <Border Grid.Column="2" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
                <StackPanel>
                  <TextBlock Text="STS READERS" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtRdSts" Text="—" Foreground="#CDD6F4" FontSize="28" FontWeight="Bold"/>
                  <TextBlock Text="readers" Foreground="#6C7086" FontSize="10"/>
                </StackPanel>
              </Border>
              <Border Grid.Column="3" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
                <StackPanel>
                  <TextBlock Text="STP READERS" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtRdStp" Text="—" Foreground="#CDD6F4" FontSize="28" FontWeight="Bold"/>
                  <TextBlock Text="readers" Foreground="#6C7086" FontSize="10"/>
                </StackPanel>
              </Border>
              <Border Grid.Column="4" Background="#313244" CornerRadius="8" Padding="14,10">
                <StackPanel>
                  <TextBlock Text="PAUSED" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtRdPaused" Text="—" Foreground="#F9E2AF" FontSize="28" FontWeight="Bold"/>
                  <TextBlock Text="swiper units" Foreground="#6C7086" FontSize="10"/>
                </StackPanel>
              </Border>
            </Grid>
            <!-- Search -->
            <Border Grid.Row="2" Background="#181825" Padding="16,8" Margin="0,8,0,0">
              <WrapPanel VerticalAlignment="Center">
                <TextBlock Text="Search:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,0"/>
                <TextBox x:Name="txtRdSearch" Width="240" Margin="0,0,16,0" ToolTip="Description, Game Id, Reader Id or IP"/>
                <TextBlock Text="Type:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,0"/>
                <Button x:Name="btnRdAll" Content="All" Style="{StaticResource BtnPurple}" Margin="0,0,4,0"/>
                <Button x:Name="btnRdSts" Content="STS" Style="{StaticResource BtnBase}"   Margin="0,0,4,0"/>
                <Button x:Name="btnRdStp" Content="STP" Style="{StaticResource BtnBase}"   Margin="0,0,16,0"/>
                <CheckBox x:Name="chkRdRetired" Content="Show retired" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,16,0"/>
                <TextBlock x:Name="txtRdCount" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center"/>
              </WrapPanel>
            </Border>
            <Border Grid.Row="3" Background="#181825" Padding="16,8">
              <StackPanel>
                <WrapPanel>
                  <TextBlock Text="UniFi URL:" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"/>
                  <TextBox x:Name="txtRdUnifiUrl" Text="https://" Width="190" Margin="0,0,12,0" ToolTip="Local HTTPS console origin, e.g. https://192.168.1.1"/>
                  <TextBlock Text="Site ID (optional):" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"/>
                  <TextBox x:Name="txtRdUnifiSite" Width="240" Margin="0,0,12,0"/>
                  <Button x:Name="btnRdUnifi" Content="Check UniFi" Style="{StaticResource BtnBlue}"/>
                  <Button x:Name="btnRdUnifiLocal" Content="Detect Local UniFi" Style="{StaticResource BtnBase}" Margin="6,0,0,0"/>
                </WrapPanel>
                <WrapPanel Margin="0,6,0,0">
                  <TextBlock Text="Certificate SHA-256 (optional):" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,6,0"/>
                  <TextBox x:Name="txtRdUnifiCert" Width="475" Margin="0,0,12,0" ToolTip="For a self-signed certificate, enter its independently verified SHA-256 fingerprint."/>
                  <Button x:Name="btnRdUnifiCert" Content="Detect Certificate" Style="{StaticResource BtnBase}" Margin="0,0,12,0"/>
                  <CheckBox x:Name="chkRdUnifiInsecure" Content="Skip certificate verification (unsafe)" Foreground="#F9E2AF" VerticalAlignment="Center"
                            ToolTip="The server identity will not be verified and the API key could be exposed. Applies only to this UniFi check."/>
                </WrapPanel>
                <TextBlock x:Name="txtRdUnifiStatus" Text="Use the local console HTTPS address and save the API key in Settings. IP matches are unverified."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,6,0,0"/>
              </StackPanel>
            </Border>
            <DataGrid x:Name="dgReaders" Grid.Row="4" Margin="12,8,12,8" CanUserSortColumns="True">
              <DataGrid.Columns>
                <DataGridTextColumn Header="Type"         Binding="{Binding Type}"        Width="60"/>
                <DataGridTextColumn Header="Description"  Binding="{Binding Description}" Width="*"/>
                <DataGridTextColumn Header="Game Id"      Binding="{Binding GameId}"      Width="170"/>
                <DataGridTextColumn Header="Reader Id"    Binding="{Binding ReaderId}"    Width="120"/>
                <DataGridTextColumn Header="IP address"   Binding="{Binding Ip}"          Width="120"/>
                <DataGridTextColumn Header="Paused"       Binding="{Binding Paused}"      Width="65"/>
                <DataGridTextColumn Header="Online"       Binding="{Binding Online}"      Width="85">
                  <DataGridTextColumn.ElementStyle>
                    <Style TargetType="TextBlock">
                      <Setter Property="Foreground" Value="#6C7086"/>
                      <Style.Triggers>
                        <DataTrigger Binding="{Binding Online}" Value="Online"><Setter Property="Foreground" Value="#A6E3A1"/></DataTrigger>
                        <DataTrigger Binding="{Binding Online}" Value="No reply"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                      </Style.Triggers>
                    </Style>
                  </DataGridTextColumn.ElementStyle>
                </DataGridTextColumn>
                <DataGridTextColumn Header="Last comms"   Binding="{Binding LastComms}"   Width="135"/>
                <DataGridTextColumn Header="UniFi AP"     Binding="{Binding UnifiAp}"     Width="150"/>
                <DataGridTextColumn Header="UniFi MAC"    Binding="{Binding UnifiMac}"    Width="145"/>
                <DataGridTextColumn Header="AP uptime"    Binding="{Binding UnifiApUptime}" Width="120"/>
                <DataGridTextColumn Header="AP radio TX retries" Binding="{Binding UnifiApRetries}" Width="200"/>
              </DataGrid.Columns>
            </DataGrid>
          </Grid>
        </TabItem>
      <!-- Access Points -->
      <TabItem Header="  Access Points  " x:Name="tabAps">
        <Grid Background="#1E1E2E">
          <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
          </Grid.RowDefinitions>
          <Border Grid.Row="0" Background="#181825" Padding="16,9">
            <Grid>
              <TextBlock x:Name="txtApStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap" Margin="0,0,420,0"
                         Text="Pings the access point range to show which APs are live."/>
              <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                <Button x:Name="btnApUnifi"  Content="🌐  Open UniFi"  Style="{StaticResource BtnPurple}" Margin="0,0,6,0" ToolTip="Starts the UniFi app on this server if needed, then opens the UniFi dashboard in your browser"/>
                <Button x:Name="btnApFileZilla" Content="📁  Open FileZilla"   Style="{StaticResource BtnPurple}" Margin="0,0,6,0" ToolTip="Opens the FileZilla Server Admin interface"/>
                <Button x:Name="btnApScan"   Content="Rescan Range"   Style="{StaticResource BtnBlue}"   Margin="0,0,6,0" ToolTip="Ping every address in the range to find APs"/>
                <Button x:Name="btnApPing"   Content="↻  Ping Now"    Style="{StaticResource BtnBase}"   Margin="0,0,6,0" ToolTip="Ping the APs already found"/>
                <Button x:Name="btnApCopy"   Content="Copy"           Style="{StaticResource BtnBase}"/>
              </StackPanel>
            </Grid>
          </Border>
          <!-- Counts -->
          <Grid Grid.Row="1" Margin="12,12,12,4">
            <Grid.ColumnDefinitions>
              <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
            </Grid.ColumnDefinitions>
            <Border Grid.Column="0" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
              <StackPanel>
                <TextBlock Text="ACCESS POINTS" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                <TextBlock x:Name="txtApTotal" Text="—" Foreground="#CBA6F7" FontSize="28" FontWeight="Bold"/>
                <TextBlock x:Name="txtApRange" Foreground="#6C7086" FontSize="10"/>
              </StackPanel>
            </Border>
            <Border Grid.Column="1" Background="#313244" CornerRadius="8" Padding="14,10" Margin="0,0,8,0">
              <StackPanel>
                <TextBlock Text="ONLINE" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                <TextBlock x:Name="txtApOnline" Text="—" Foreground="#A6E3A1" FontSize="28" FontWeight="Bold"/>
                <TextBlock Text="answering ping" Foreground="#6C7086" FontSize="10"/>
              </StackPanel>
            </Border>
            <Border Grid.Column="2" Background="#313244" CornerRadius="8" Padding="14,10">
              <StackPanel>
                <TextBlock Text="OFFLINE" Foreground="#6C7086" FontSize="10" FontWeight="SemiBold"/>
                <TextBlock x:Name="txtApOffline" Text="—" Foreground="#F38BA8" FontSize="28" FontWeight="Bold"/>
                <TextBlock Text="found before, not answering now" Foreground="#6C7086" FontSize="10"/>
              </StackPanel>
            </Border>
          </Grid>
          <!-- Settings row -->
          <Border Grid.Row="2" Background="#181825" Padding="16,8" Margin="0,8,0,0">
            <WrapPanel VerticalAlignment="Center">
              <TextBlock Text="Range" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,4"/>
              <TextBox x:Name="txtApFrom" Width="105" Margin="0,0,4,4"/>
              <TextBlock Text="to" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,4,4"/>
              <TextBox x:Name="txtApTo" Width="105" Margin="0,0,16,4"/>
              <TextBlock Text="Ping every" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,4"/>
              <TextBox x:Name="txtApEvery" Width="50" Margin="0,0,4,4" ToolTip="Seconds between pings of the known APs (15 to 3600)"/>
              <TextBlock Text="sec" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,16,4"/>
              <TextBlock Text="UniFi address" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,4"/>
              <TextBox x:Name="txtApUrl" Width="230" Margin="0,0,8,4" ToolTip="The page Open UniFi launches, e.g. https://unifi.ui.com or https://192.168.1.1"/>
              <Button x:Name="btnApSave" Content="Save" Style="{StaticResource BtnPurple}" Margin="0,0,0,4"/>
            </WrapPanel>
          </Border>
          <DataGrid x:Name="dgAps" Grid.Row="3" Margin="12,8,12,8" CanUserSortColumns="True">
            <DataGrid.Columns>
              <DataGridTextColumn Header="Status" Binding="{Binding Status}" Width="95">
                <DataGridTextColumn.ElementStyle>
                  <Style TargetType="TextBlock">
                    <Setter Property="Foreground" Value="#CDD6F4"/>
                    <Style.Triggers>
                      <DataTrigger Binding="{Binding Status}" Value="Online"><Setter Property="Foreground" Value="#A6E3A1"/></DataTrigger>
                      <DataTrigger Binding="{Binding Status}" Value="Offline"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                    </Style.Triggers>
                  </Style>
                </DataGridTextColumn.ElementStyle>
              </DataGridTextColumn>
              <DataGridTextColumn Header="IP address" Binding="{Binding Ip}"       Width="120" SortMemberPath="SortKey"/>
              <DataGridTextColumn Header="Name"       Binding="{Binding Name}"     Width="*"/>
              <DataGridTextColumn Header="Ping"       Binding="{Binding Ms}"       Width="75"/>
              <DataGridTextColumn Header="Last seen"  Binding="{Binding LastSeen}" Width="140"/>
              <DataGridTextColumn Header="Since"      Binding="{Binding Since}"    Width="140"/>
            </DataGrid.Columns>
          </DataGrid>
          <Border Grid.Row="4" Background="#181825" Padding="16,9">
            <StackPanel Orientation="Horizontal">
              <Button x:Name="btnApPingWin" Content="📶  Continuous Ping" Style="{StaticResource BtnBlue}" Margin="0,0,6,0"/>
              <Button x:Name="btnApForget"  Content="✕  Forget"          Style="{StaticResource BtnRed}"/>
              <TextBlock Text="Select an AP first. Forget removes an AP that was taken out, so it stops showing as offline."
                         Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" Margin="14,0,0,0" TextWrapping="Wrap"/>
            </StackPanel>
          </Border>
        </Grid>
      </TabItem>
      <!-- Devices -->
      <TabItem Header="  Devices  ">
        <Grid Background="#1E1E2E">
          <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
          </Grid.RowDefinitions>
          <Border Grid.Row="0" Background="#181825" Padding="16,9">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto"/>
                <ColumnDefinition Width="*"/>
                <ColumnDefinition Width="Auto"/>
              </Grid.ColumnDefinitions>
              <StackPanel Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center">
                <TextBlock Text="Device name:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,8,0"/>
                <TextBox x:Name="txtDevName" Width="200" Margin="0,0,8,0" ToolTip="Computer name, e.g. FRONTDESK-PC"/>
                <Button x:Name="btnDevAdd" Content="Add Device" Style="{StaticResource BtnPurple}"/>
              </StackPanel>
              <TextBlock Grid.Column="1" x:Name="txtDevStatus" Foreground="#6C7086" FontSize="12"
                         VerticalAlignment="Center" Margin="14,0,0,0"/>
              <StackPanel Grid.Column="2" Orientation="Horizontal">
                <TextBlock Text="Check every" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" Margin="0,0,6,0"/>
                <TextBox x:Name="txtDevEvery" Width="50" Margin="0,0,4,0" VerticalAlignment="Center"
                         ToolTip="Seconds between automatic device checks (30 to 3600). Press Enter to apply."/>
                <TextBlock Text="sec" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" Margin="0,0,14,0"/>
                <Button x:Name="btnDevDiscover" Content="Discover..." Style="{StaticResource BtnPurple}" Margin="0,0,6,0"/>
                <Button x:Name="btnDevCheck"    Content="Check Now"   Style="{StaticResource BtnBlue}"/>
              </StackPanel>
            </Grid>
          </Border>
          <DataGrid x:Name="dgDevices" Grid.Row="1" Margin="12,8,12,8" RowDetailsVisibilityMode="VisibleWhenSelected">
            <DataGrid.RowDetailsTemplate>
              <DataTemplate>
                <Border Background="#181825" BorderBrush="#CBA6F7" BorderThickness="2,0,0,0" Padding="14,10" Margin="0,0,0,4">
                  <StackPanel>
                    <WrapPanel>
                      <Button Tag="Connect"  Content="🖥  Connect (RDP)" Style="{StaticResource BtnGreen}"  Margin="0,0,6,4"
                              ToolTip="Joins the signed-in user's screen without signing them out. Opens a normal session when nobody is signed in."/>
                      <Button Tag="Ping"     Content="📶  Ping"          Style="{StaticResource BtnBlue}"   Margin="0,0,6,4"/>
                      <Button Tag="Services" Content="⚙  Services"       Style="{StaticResource BtnPurple}" Margin="0,0,6,4"/>
                          <Button Tag="RemoteAdmin" Content="Admin Tasks..." Style="{StaticResource BtnPurple}" Margin="0,0,6,4"
                              ToolTip="Run fixed remote RDP and approved service checks/actions."/>
                      <Button Tag="Snapshot" Content="📋  Snapshot"       Style="{StaticResource BtnBlue}"   Margin="0,0,6,4"
                              ToolTip="Pulls the newest logs from this station and lists what looks wrong"/>
                      <Button Tag="Software" Content="⬇  Software"       Style="{StaticResource BtnPurple}" Margin="0,0,20,4"/>
                      <Button Tag="Remove"   Content="✕  Remove"         Style="{StaticResource BtnRed}"    Margin="0,0,0,4"/>
                    </WrapPanel>
                    <TextBlock Foreground="#6C7086" FontSize="11" Margin="0,4,0,0" TextWrapping="Wrap">
                      <Run Text="{Binding Name, Mode=OneWay}"/><Run Text="  ·  IP "/><Run Text="{Binding CurrentIP, Mode=OneWay}"/><Run Text="  ·  last known "/><Run Text="{Binding LastKnownIP, Mode=OneWay}"/><Run Text="  ·  click the row again to close"/>
                    </TextBlock>
                  </StackPanel>
                </Border>
              </DataTemplate>
            </DataGrid.RowDetailsTemplate>
            <DataGrid.Columns>
              <DataGridTextColumn Header="Device"        Binding="{Binding Name}"        Width="150"/>
              <DataGridTextColumn Header="Status"        Binding="{Binding Status}"      Width="130">
                <DataGridTextColumn.ElementStyle>
                  <Style TargetType="TextBlock">
                    <Setter Property="Foreground" Value="#CDD6F4"/>
                    <Style.Triggers>
                    <DataTrigger Binding="{Binding Status}" Value="Online"><Setter Property="Foreground" Value="#A6E3A1"/></DataTrigger>
                    <DataTrigger Binding="{Binding Status}" Value="Online (no RDP)"><Setter Property="Foreground" Value="#F9E2AF"/></DataTrigger>
                    <DataTrigger Binding="{Binding Status}" Value="Online (no DNS)"><Setter Property="Foreground" Value="#F9E2AF"/></DataTrigger>
                    <DataTrigger Binding="{Binding Status}" Value="Offline"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                    <DataTrigger Binding="{Binding Status}" Value="Unresolved"><Setter Property="Foreground" Value="#FAB387"/></DataTrigger>
                    </Style.Triggers>
                  </Style>
                </DataGridTextColumn.ElementStyle>
              </DataGridTextColumn>
              <DataGridTextColumn Header="Current IP"    Binding="{Binding CurrentIP}"   Width="115"/>
              <DataGridTextColumn Header="Last known IP" Binding="{Binding LastKnownIP}" Width="115"/>
              <DataGridTextColumn Header="Last seen"     Binding="{Binding LastSeen}"    Width="150"/>
              <DataGridTextColumn Header="Details"       Binding="{Binding Detail}"      Width="*"/>
            </DataGrid.Columns>
          </DataGrid>
          <!-- Remote services panel (covers the Devices list while open) -->
          <Grid x:Name="pnlRemote" Grid.RowSpan="3" Background="#1E1E2E" Visibility="Collapsed">
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
              <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#181825" Padding="16,9">
              <StackPanel>
                <StackPanel Orientation="Horizontal">
                  <TextBlock Text="Computer:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,8,0"/>
                  <TextBox x:Name="txtRemHost" Width="200" Margin="0,0,8,0" ToolTip="Computer name or IP"/>
                  <Button x:Name="btnRemLoad"  Content="Load Services" Style="{StaticResource BtnBlue}" Margin="0,0,6,0"/>
                  <Button x:Name="btnRemClose" Content="Close"         Style="{StaticResource BtnBase}"/>
                </StackPanel>
                <TextBlock x:Name="txtRemStatus" Foreground="#6C7086" FontSize="12" TextWrapping="Wrap" Margin="0,8,0,0"
                           Text="Uses your Windows login. You must be an administrator on the remote PC."/>
              </StackPanel>
            </Border>
            <DataGrid x:Name="dgRemote" Grid.Row="1" Margin="12,8,12,8">
              <DataGrid.Columns>
                <DataGridTextColumn Header="Service / Process" Binding="{Binding Display}" Width="*"/>
                <DataGridTextColumn Header="Name"    Binding="{Binding Name}"      Width="160"/>
                <DataGridTextColumn Header="Status"  Binding="{Binding Status}"    Width="110">
                  <DataGridTextColumn.ElementStyle>
                    <Style TargetType="TextBlock">
                      <Setter Property="Foreground" Value="#CDD6F4"/>
                      <Style.Triggers>
                        <DataTrigger Binding="{Binding Status}" Value="Running"><Setter Property="Foreground" Value="#A6E3A1"/></DataTrigger>
                        <DataTrigger Binding="{Binding Status}" Value="Stopped"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                        <DataTrigger Binding="{Binding Status}" Value="Not running"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                        <DataTrigger Binding="{Binding Status}" Value="Error"><Setter Property="Foreground" Value="#FAB387"/></DataTrigger>
                      </Style.Triggers>
                    </Style>
                  </DataGridTextColumn.ElementStyle>
                </DataGridTextColumn>
                <DataGridTextColumn Header="Startup" Binding="{Binding StartType}" Width="100"/>
                <DataGridTextColumn Header="Details" Binding="{Binding Detail}" Width="250"/>
              </DataGrid.Columns>
            </DataGrid>
            <Border Grid.Row="2" Background="#181825" Padding="16,9">
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnRemStart"   Content="▶  Start"   Style="{StaticResource BtnGreen}"  Margin="0,0,6,0"/>
                <Button x:Name="btnRemStop"    Content="■  Stop"    Style="{StaticResource BtnRed}"    Margin="0,0,6,0"/>
                <Button x:Name="btnRemRestart" Content="↺  Restart" Style="{StaticResource BtnYellow}" Margin="0,0,6,0"/>
                <Button x:Name="btnRemStack"   Content="↺  Restart EMBED Stack" Style="{StaticResource BtnPurple}" Visibility="Collapsed"/>
                <TextBlock Text="Start / Stop / Restart act on the selected row" Foreground="#6C7086" FontSize="12"
                           VerticalAlignment="Center" Margin="14,0,0,0"/>
              </StackPanel>
            </Border>
          </Grid>
          <!-- Fixed remote-admin tasks; this is intentionally not an arbitrary command interface. -->
          <Grid x:Name="pnlRemoteAdmin" Grid.RowSpan="3" Background="#1E1E2E" Visibility="Collapsed">
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
              <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#181825" Padding="16,9">
              <StackPanel>
                <WrapPanel VerticalAlignment="Center">
                  <TextBlock Text="Computer:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,8,0"/>
                  <TextBox x:Name="txtAdminHost" Width="170" Margin="0,0,8,0"
                           ToolTip="For HTTP, use the exact host/IP listed in this PC's TrustedHosts. For HTTPS, use a hostname covered by the trusted target certificate."/>
                  <ComboBox x:Name="cmbAdminTransport" Width="150" SelectedIndex="0" Margin="0,0,8,0"
                            ToolTip="HTTP requires an exact TrustedHosts entry; HTTPS requires a trusted matching certificate; WMI/DCOM requires RPC firewall access.">
                    <ComboBoxItem Content="HTTP (TrustedHosts)"/>
                    <ComboBoxItem Content="HTTPS (TLS)"/>
                    <ComboBoxItem Content="WMI / DCOM"/>
                  </ComboBox>
                  <Button x:Name="btnAdminCheck" Content="Check Connection / RDP" Style="{StaticResource BtnBlue}" Margin="0,0,6,0"/>
                  <Button x:Name="btnAdminEnableRdp" Content="Enable RDP" Style="{StaticResource BtnGreen}" Margin="0,0,6,0"/>
                  <Button x:Name="btnAdminEnableWinRm" Content="Enable WinRM (WMI)" Style="{StaticResource BtnGreen}" Margin="0,0,6,0"
                          ToolTip="Uses WMI/DCOM to run the fixed WinRM quickconfig task on the target. Select WMI / DCOM first."/>
                  <Button x:Name="btnAdminLoadServices" Content="Check Services" Style="{StaticResource BtnPurple}" Margin="0,0,6,0"/>
                  <Button x:Name="btnAdminClose" Content="Close" Style="{StaticResource BtnBase}"/>
                </WrapPanel>
                <TextBlock Text="HTTP requires the exact target in this PC's TrustedHosts; HTTPS requires a trusted matching certificate; WMI/DCOM needs TCP 135 plus dynamic RPC firewall access. Use Enable WinRM (WMI) to configure the target's HTTP listener and firewall rule. Credentials are requested each time and never saved."
                           Foreground="#F9E2AF" FontSize="11" TextWrapping="Wrap" Margin="0,8,0,0"/>
              </StackPanel>
            </Border>
            <TextBlock Grid.Row="1" x:Name="txtAdminStatus" Foreground="#6C7086" FontSize="12"
                       TextWrapping="Wrap" Margin="16,8,16,0"
                       Text="Check the selected transport and RDP status before running a task."/>
            <DataGrid x:Name="dgAdminServices" Grid.Row="2" Margin="12,8,12,8">
              <DataGrid.Columns>
                <DataGridTextColumn Header="Service / Process" Binding="{Binding Display}" Width="*"/>
                <DataGridTextColumn Header="Name" Binding="{Binding Name}" Width="160"/>
                <DataGridTextColumn Header="Status" Binding="{Binding Status}" Width="110"/>
                <DataGridTextColumn Header="Startup" Binding="{Binding StartType}" Width="100"/>
                <DataGridTextColumn Header="Details" Binding="{Binding Detail}" Width="250"/>
              </DataGrid.Columns>
            </DataGrid>
            <Border Grid.Row="3" Background="#181825" Padding="16,9">
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnAdminStartService" Content="▶  Start Selected Service" Style="{StaticResource BtnGreen}" Margin="0,0,6,0"/>
                <Button x:Name="btnAdminRestartService" Content="↺  Restart Selected Service" Style="{StaticResource BtnYellow}" Margin="0,0,6,0"/>
                <TextBlock Text="Only Print Spooler, TeamViewer, and AnyDesk services can be controlled. AnyDesk.exe is check-only."
                           Foreground="#6C7086" FontSize="11" VerticalAlignment="Center" Margin="8,0,0,0" TextWrapping="Wrap"/>
              </StackPanel>
            </Border>
          </Grid>
          <!-- Discover panel (covers the Devices list while open) -->
          <Grid x:Name="pnlDiscover" Grid.RowSpan="3" Background="#1E1E2E" Visibility="Collapsed">
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
              <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#181825" Padding="16,9">
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnDscScan" Content="Scan Network" Style="{StaticResource BtnBlue}"/>
                <TextBlock x:Name="txtDscStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center"
                           Margin="14,0,0,0" Text="Scans this server's network for PCs. Nothing is added until you tick it."/>
              </StackPanel>
            </Border>
            <Border Grid.Row="1" Background="#181825" Padding="16,0,16,9">
              <WrapPanel VerticalAlignment="Center">
                <CheckBox x:Name="chkDscRdp"     Content="Only PCs with Remote Desktop open" IsChecked="True"
                          Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,16,0"/>
                <CheckBox x:Name="chkDscReaders" Content="Hide GURU card readers" IsChecked="True"
                          Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,16,0"/>
                <CheckBox x:Name="chkDscAuto"    Content="Add new PCs automatically after each scan" IsChecked="True"
                          Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,16,0"/>
                <TextBlock Text="Search:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,0"/>
                <TextBox x:Name="txtDscSearch" Width="160" Margin="0,0,16,0"/>
                <TextBlock x:Name="txtDscCount" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center"/>
              </WrapPanel>
            </Border>
            <DataGrid x:Name="dgDisc" Grid.Row="2" Margin="12,8,12,8" IsReadOnly="False">
              <DataGrid.Columns>
                <DataGridTemplateColumn Header="Add" Width="55">
                  <DataGridTemplateColumn.CellTemplate>
                    <DataTemplate>
                      <CheckBox IsChecked="{Binding Selected, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}"
                                HorizontalAlignment="Center" VerticalAlignment="Center"/>
                    </DataTemplate>
                  </DataGridTemplateColumn.CellTemplate>
                </DataGridTemplateColumn>
                <DataGridTextColumn Header="Name"           Binding="{Binding Name, Mode=OneWay}" Width="210" IsReadOnly="True"/>
                <DataGridTextColumn Header="IP address"     Binding="{Binding Ip, Mode=OneWay}"   Width="120" IsReadOnly="True"/>
                <DataGridTextColumn Header="Remote Desktop" Binding="{Binding Rdp, Mode=OneWay}"  Width="125" IsReadOnly="True"/>
                <DataGridTextColumn Header="Note"           Binding="{Binding Note, Mode=OneWay}" Width="*"   IsReadOnly="True"/>
              </DataGrid.Columns>
            </DataGrid>
            <Border Grid.Row="3" Background="#181825" Padding="16,9">
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnDscAdd"    Content="Add Selected"    Style="{StaticResource BtnGreen}"  Margin="0,0,6,0"/>
                <Button x:Name="btnDscIgnore" Content="Ignore Selected" Style="{StaticResource BtnYellow}" Margin="0,0,6,0"/>
                <Button x:Name="btnDscClose"  Content="Close"           Style="{StaticResource BtnBase}"/>
                <TextBlock Text="Ignored devices stay hidden in future scans" Foreground="#6C7086" FontSize="12"
                           VerticalAlignment="Center" Margin="14,0,0,0"/>
              </StackPanel>
            </Border>
          </Grid>
          <!-- Station snapshot panel (covers the Devices list while open) -->
          <Grid x:Name="pnlStationSnap" Grid.RowSpan="3" Background="#1E1E2E" Visibility="Collapsed">
            <Grid.RowDefinitions>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="*"/>
              <RowDefinition Height="Auto"/>
              <RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Border Grid.Row="0" Background="#181825" Padding="16,9">
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width="*"/>
                  <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel Grid.Column="0">
                  <TextBlock x:Name="txtSsTitle" Text="Station snapshot" Foreground="#CBA6F7" FontSize="14" FontWeight="SemiBold"/>
                  <TextBlock x:Name="txtSsStatus" Foreground="#6C7086" FontSize="12" TextWrapping="Wrap" Margin="0,4,0,0"/>
                </StackPanel>
                <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center">
                  <TextBlock Text="Logs to pull" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" Margin="0,0,6,0"/>
                  <TextBox x:Name="txtSsCount" Width="40" Margin="0,0,10,0" VerticalAlignment="Center" ToolTip="Newest log files to copy from each log type the station runs (1 to 10)"/>
                  <Button x:Name="btnSsRun"   Content="↻  Run Again" Style="{StaticResource BtnBlue}" Margin="0,0,6,0"/>
                  <Button x:Name="btnSsClose" Content="Close"        Style="{StaticResource BtnBase}"/>
                </StackPanel>
              </Grid>
            </Border>
            <DataGrid x:Name="dgSsFindings" Grid.Row="1" Margin="12,8,12,4" CanUserSortColumns="True">
              <DataGrid.Columns>
                <DataGridTextColumn Header="Level" Binding="{Binding Severity, Mode=OneWay}" Width="75" IsReadOnly="True">
                  <DataGridTextColumn.ElementStyle>
                    <Style TargetType="TextBlock">
                      <Setter Property="Foreground" Value="#CDD6F4"/>
                      <Style.Triggers>
                        <DataTrigger Binding="{Binding Severity}" Value="Error"><Setter Property="Foreground" Value="#F38BA8"/></DataTrigger>
                        <DataTrigger Binding="{Binding Severity}" Value="Warning"><Setter Property="Foreground" Value="#F9E2AF"/></DataTrigger>
                        <DataTrigger Binding="{Binding Severity}" Value="OK"><Setter Property="Foreground" Value="#A6E3A1"/></DataTrigger>
                        <DataTrigger Binding="{Binding Severity}" Value="Info"><Setter Property="Foreground" Value="#89B4FA"/></DataTrigger>
                      </Style.Triggers>
                    </Style>
                  </DataGridTextColumn.ElementStyle>
                </DataGridTextColumn>
                <DataGridTextColumn Header="Source"      Binding="{Binding Source, Mode=OneWay}"  Width="95"  IsReadOnly="True"/>
                <DataGridTextColumn Header="Finding"     Binding="{Binding Finding, Mode=OneWay}" Width="2*"  IsReadOnly="True"/>
                <DataGridTextColumn Header="Times"       Binding="{Binding Times, Mode=OneWay}"   Width="70"  IsReadOnly="True"/>
                <DataGridTextColumn Header="Last seen"   Binding="{Binding Last, Mode=OneWay}"    Width="140" IsReadOnly="True"/>
                <DataGridTextColumn Header="What to try" Binding="{Binding Fix, Mode=OneWay}"     Width="2*"  IsReadOnly="True"/>
              </DataGrid.Columns>
            </DataGrid>
            <TextBox x:Name="txtSsDetail" Grid.Row="2" Height="110" Margin="12,4,12,8" IsReadOnly="True" FontFamily="Consolas" FontSize="11"
                     VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Auto" TextWrapping="NoWrap"/>
            <Border Grid.Row="3" Background="#181825" Padding="16,9">
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnSsCopy"  Content="Copy for Ticket"     Style="{StaticResource BtnGreen}"  Margin="0,0,6,0" ToolTip="Copies the findings and the snapshot path"/>
                <Button x:Name="btnSsOpen"  Content="Open Snapshot"       Style="{StaticResource BtnBlue}"   Margin="0,0,6,0" ToolTip="Shows the zip with the copied logs"/>
                <Button x:Name="btnSsRules" Content="Edit Findings List"  Style="{StaticResource BtnPurple}" Margin="0,0,6,0" ToolTip="The error text the dashboard looks for and what to tell the agent"/>
                <Button x:Name="btnSsShowAll" Content="Show All"          Style="{StaticResource BtnBlue}"   Margin="0,0,6,0" Visibility="Collapsed" ToolTip="Lists every finding, not just the main one"/>
                <TextBlock Text="Select a finding to see the log line it came from" Foreground="#6C7086" FontSize="12"
                           VerticalAlignment="Center" Margin="14,0,0,0"/>
              </StackPanel>
            </Border>
          </Grid>
        </Grid>
      </TabItem>
      <!-- Software -->
      <TabItem Header="  Software  " x:Name="tabSoftware">
        <Grid Background="#1E1E2E">
          <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
          </Grid.RowDefinitions>
          <Border Grid.Row="0" Background="#181825" Padding="16,9">
            <StackPanel Orientation="Horizontal">
              <TextBlock Text="Station:" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,8,0"/>
              <TextBox x:Name="txtSwStation" Width="220" Margin="0,0,14,0" ToolTip="Computer name or IP (or pick a device on the Devices tab and click Software...)"/>
              <TextBlock x:Name="txtSwStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"
                         Text="Pick a package, enter the station, then Copy or Copy + Install."/>
            </StackPanel>
          </Border>
          <DataGrid x:Name="dgPackages" Grid.Row="1" Margin="12,8,12,8" IsReadOnly="False" CanUserAddRows="False" CanUserDeleteRows="False">
            <DataGrid.Columns>
              <DataGridTextColumn Header="Package"           Binding="{Binding Name, Mode=OneWay}"      Width="170" IsReadOnly="True"/>
              <DataGridTextColumn Header="Installer (server)" Binding="{Binding Installer, Mode=OneWay}" Width="2*" IsReadOnly="True"/>
              <DataGridTextColumn Header="Copies"            Binding="{Binding Copy, Mode=OneWay}"      Width="110" IsReadOnly="True"/>
              <DataGridTextColumn Header="Install arguments (double-click to edit)" Binding="{Binding Args, Mode=TwoWay, UpdateSourceTrigger=LostFocus}" Width="*"/>
              <DataGridTextColumn Header="Last result"       Binding="{Binding Result, Mode=OneWay}"    Width="*" IsReadOnly="True"/>
            </DataGrid.Columns>
          </DataGrid>
          <Border Grid.Row="2" Background="#181825" Padding="16,9">
            <Grid>
              <StackPanel Orientation="Horizontal">
                <Button x:Name="btnSwCopy"    Content="⬇  Copy to Station"  Style="{StaticResource BtnBlue}"  Margin="0,0,6,0" ToolTip="Places the installer on the station without running it"/>
                <Button x:Name="btnSwInstall" Content="⬇  Copy + Install"   Style="{StaticResource BtnGreen}" Margin="0,0,6,0" ToolTip="Places the installer on the station and runs it silently"/>
                <Button x:Name="btnSwOpen"    Content="Open on Station"     Style="{StaticResource BtnBase}"/>
              </StackPanel>
              <Button x:Name="btnSwRemove" Content="Remove Package" Style="{StaticResource BtnRed}" HorizontalAlignment="Right"/>
            </Grid>
          </Border>
          <TextBox x:Name="txtSwLog" Grid.Row="3" Height="130" Margin="12,8,12,8" IsReadOnly="True" FontFamily="Consolas" FontSize="11"
                   VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Auto" TextWrapping="NoWrap"/>
          <Border Grid.Row="4" Background="#313244" CornerRadius="8" Padding="14,10" Margin="12,0,12,10">
            <StackPanel>
              <TextBlock Text="ADD PACKAGE" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,8"/>
              <WrapPanel>
                <TextBlock Text="Name" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,6"/>
                <TextBox x:Name="txtPkgName" Width="150" Margin="0,0,12,6" ToolTip="e.g. Kiosk"/>
                <TextBlock Text="Installer" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,6"/>
                <TextBox x:Name="txtPkgPath" Width="300" Margin="0,0,4,6" ToolTip="Full path of the .exe or .msi on this server"/>
                <Button x:Name="btnPkgBrowse" Content="..." Style="{StaticResource BtnBase}" Margin="0,0,12,6"/>
                <TextBlock Text="Arguments" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,6"/>
                <TextBox x:Name="txtPkgArgs" Width="160" Margin="0,0,12,6" ToolTip="Silent install switches, e.g. /S, /quiet, /VERYSILENT. MSI defaults to /qn /norestart."/>
                <CheckBox x:Name="chkPkgFolder" Content="Copy whole folder" IsChecked="True" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,12,6"
                          ToolTip="On = copy every file next to the installer (needed by most installers)"/>
                <Button x:Name="btnPkgAdd"  Content="Add"            Style="{StaticResource BtnPurple}" Margin="0,0,6,6"/>
                <Button x:Name="btnPkgScan" Content="Scan Folder..." Style="{StaticResource BtnBlue}"   Margin="0,0,0,6" ToolTip="Add every .exe / .msi found in a server folder"/>
              </WrapPanel>
              <StackPanel Orientation="Horizontal" Margin="0,4,0,0">
                <TextBlock Text="Station folder" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,6,0"/>
                <TextBox x:Name="txtSwRoot" Width="260" Margin="0,0,6,0" ToolTip="Where installers are placed on the station (each package gets its own subfolder)"/>
                <Button x:Name="btnSwRootSave" Content="Save" Style="{StaticResource BtnBase}"/>
              </StackPanel>
            </StackPanel>
          </Border>
        </Grid>
      </TabItem>
      <!-- Settings -->
      <TabItem Header="  Settings  ">
        <ScrollViewer Background="#1E1E2E" VerticalScrollBarVisibility="Auto">
          <StackPanel Margin="20,16,20,20">
            <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,14">
              <StackPanel>
                <TextBlock Text="UNIFI API" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,4"/>
                <TextBlock Text="The API key is encrypted for this Windows user on this computer. Use the same account to run the dashboard."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,10"/>
                <WrapPanel>
                  <TextBlock Text="Network API key" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,10,0"/>
                  <PasswordBox x:Name="pwdUnifiApiKey" Width="320" Margin="0,0,10,0"/>
                  <TextBlock x:Name="txtUnifiKeyHint" Foreground="#6C7086" FontSize="11" VerticalAlignment="Center"/>
                </WrapPanel>
                <WrapPanel Margin="0,10,0,0">
                  <Button x:Name="btnUnifiKeySave" Content="Save API Key" Style="{StaticResource BtnPurple}" Margin="0,0,8,0"/>
                  <Button x:Name="btnUnifiKeyClear" Content="Remove Saved Key" Style="{StaticResource BtnBase}" Margin="0,0,8,0"/>
                  <TextBlock x:Name="txtUnifiKeyStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"/>
                </WrapPanel>
              </StackPanel>
            </Border>
            <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,14">
              <StackPanel>
                <TextBlock Text="SCHEDULES" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,4"/>
                <TextBlock Text="The device check interval is set on the Devices tab."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,14"/>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="210"/>
                    <ColumnDefinition Width="*"/>
                  </Grid.ColumnDefinitions>
                  <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                  </Grid.RowDefinitions>
                  <TextBlock Grid.Row="0" Text="Database version + SQL tab" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="0" Grid.Column="1" Text="Every 24 hours, at startup, and when you click Refresh" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="1" Text="History logs" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="1" Grid.Column="1" Text="Kept for 3 days" Foreground="#6C7086" VerticalAlignment="Center" Margin="0,0,0,10"/>
                </Grid>
              </StackPanel>
            </Border>
                        <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,0,0,14">
                            <StackPanel>
                                <TextBlock Text="SQL LOG MAINTENANCE" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,4"/>
                                <TextBlock Text="The backup directory is on the SQL Server host. The dashboard writes ECS7_Log.trn inside it; the shrink target is in MB."
                                                     Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,14"/>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="210"/>
                                        <ColumnDefinition Width="*"/>
                                    </Grid.ColumnDefinitions>
                                    <Grid.RowDefinitions>
                                        <RowDefinition Height="Auto"/>
                                        <RowDefinition Height="Auto"/>
                                        <RowDefinition Height="Auto"/>
                                        <RowDefinition Height="Auto"/>
                                        <RowDefinition Height="Auto"/>
                                    </Grid.RowDefinitions>
                                    <TextBlock Grid.Row="0" Text="Logical log file name" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                                    <TextBox x:Name="txtSqlLogicalLogName" Grid.Row="0" Grid.Column="1" HorizontalAlignment="Stretch" Margin="0,0,0,10" ToolTip="SQL logical file name, for example ECS7_log or ECS7_Seabrook_Log"/>
                                    <TextBlock Grid.Row="1" Text="Shrink target (MB)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                                    <TextBox x:Name="txtSqlShrinkTarget" Grid.Row="1" Grid.Column="1" Width="100" HorizontalAlignment="Left" Margin="0,0,0,10" ToolTip="1 to 10240 MB"/>
                                    <TextBlock Grid.Row="2" Text="File growth increment (MB)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                                    <TextBox x:Name="txtSqlGrowthMb" Grid.Row="2" Grid.Column="1" Width="100" HorizontalAlignment="Left" Margin="0,0,0,10" ToolTip="1 to 10240 MB"/>
                                    <TextBlock Grid.Row="3" Text="Backup directory (SQL Server)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                                    <TextBox x:Name="txtSqlBackupDirectory" Grid.Row="3" Grid.Column="1" HorizontalAlignment="Stretch" Margin="0,0,0,10" ToolTip="Absolute drive path or UNC directory on the SQL Server host"/>
                                    <TextBlock Grid.Row="4" Text="Maximum full backup age (minutes)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10" TextWrapping="Wrap"/>
                                    <TextBox x:Name="txtSqlFullBackupAge" Grid.Row="4" Grid.Column="1" Width="100" HorizontalAlignment="Left" Margin="0,0,0,10" ToolTip="A full backup must have finished within this many minutes. 5 to 1440."/>
                                </Grid>
                                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                                    <Button x:Name="btnSqlMaintenanceSave" Content="Save Log Settings" Style="{StaticResource BtnPurple}" Margin="0,0,8,0"/>
                                    <TextBlock x:Name="txtSqlMaintenanceSettingsStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"/>
                                </StackPanel>
                            </StackPanel>
                        </Border>
            <Border Background="#313244" CornerRadius="8" Padding="18">
              <StackPanel>
                <TextBlock Text="EMAIL ALERTS (SMTP)" Foreground="#CBA6F7" FontSize="11"
                           FontWeight="SemiBold" Margin="0,0,0,4"/>
                <TextBlock Text="Sends an email to the support address when a service goes offline repeatedly within a time window."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,14"/>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="210"/>
                    <ColumnDefinition Width="*"/>
                  </Grid.ColumnDefinitions>
                  <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                  </Grid.RowDefinitions>
                  <TextBlock Grid.Row="0" Grid.Column="0" Text="Enable email alerts" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <CheckBox x:Name="chkSmtpEnabled" Grid.Row="0" Grid.Column="1" Style="{StaticResource SwitchToggle}" HorizontalAlignment="Left" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="1" Grid.Column="0" Text="SMTP server" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpServer" Grid.Row="1" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="2" Grid.Column="0" Text="Port" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpPort" Grid.Row="2" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="3" Grid.Column="0" Text="Use SSL / TLS (STARTTLS)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <CheckBox x:Name="chkSmtpSsl" Grid.Row="3" Grid.Column="1" Style="{StaticResource SwitchToggle}" HorizontalAlignment="Left" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="4" Grid.Column="0" Text="Username (optional)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpUser" Grid.Row="4" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="5" Grid.Column="0" Text="Password (optional)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <StackPanel Grid.Row="5" Grid.Column="1" Orientation="Horizontal" Margin="0,0,0,10"><PasswordBox x:Name="pwdSmtp" Width="320"/><TextBlock x:Name="txtPwdHint" Foreground="#6C7086" FontSize="11" VerticalAlignment="Center" Margin="10,0,0,0"/></StackPanel>
                  <TextBlock Grid.Row="6" Grid.Column="0" Text="From address" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpFrom" Grid.Row="6" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="7" Grid.Column="0" Text="Send alerts to" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpTo" Grid.Row="7" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10" ToolTip="Support email address. Separate several addresses with commas."/>
                  <TextBlock Grid.Row="8" Grid.Column="0" Text="Alert after offline events" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpThreshold" Grid.Row="8" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10" ToolTip="Number of times a service goes offline before an email is sent"/>
                  <TextBlock Grid.Row="9" Grid.Column="0" Text="...within (minutes)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpWindow" Grid.Row="9" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="10" Grid.Column="0" Text="Resend cooldown (minutes)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSmtpCooldown" Grid.Row="10" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10" ToolTip="Minimum time before another email is sent for the same service"/>
                </Grid>
                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                  <Button x:Name="btnSmtpSave" Content="Save Settings"    Style="{StaticResource BtnPurple}" Margin="0,0,8,0"/>
                  <Button x:Name="btnSmtpTest" Content="Send Test Email"  Style="{StaticResource BtnBlue}"/>
                  <TextBlock x:Name="txtSmtpStatus" Foreground="#6C7086" FontSize="12"
                             VerticalAlignment="Center" Margin="14,0,0,0"/>
                </StackPanel>
              </StackPanel>
            </Border>
            <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,14,0,0">
              <StackPanel>
                <TextBlock Text="SUPPORT SNAPSHOTS" Foreground="#CBA6F7" FontSize="11" FontWeight="SemiBold" Margin="0,0,0,4"/>
                <TextBlock Text="Old snapshots are deleted automatically whenever a new one is made and when the dashboard starts. Set Keep to 1 to only keep the latest one."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,14"/>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="210"/>
                    <ColumnDefinition Width="*"/>
                  </Grid.ColumnDefinitions>
                  <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                  </Grid.RowDefinitions>
                  <TextBlock Grid.Row="0" Text="Keep last (snapshots)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSnapKeep" Grid.Row="0" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="1" Text="Delete after (days, 0 = never)" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSnapDays" Grid.Row="1" Grid.Column="1" HorizontalAlignment="Left" Width="80" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="2" Text="SQL Server" Foreground="#CDD6F4" VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtSqlServer" Grid.Row="2" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10"
                           ToolTip="localhost, SERVER\INSTANCE or SERVER,PORT. Used by snapshots and Discover."/>
                </Grid>
                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                  <Button x:Name="btnSnapSave" Content="Save Snapshot Settings" Style="{StaticResource BtnPurple}" Margin="0,0,8,0"/>
                  <Button x:Name="btnSnapOpen" Content="Open Snapshot Folder"   Style="{StaticResource BtnBlue}"/>
                  <TextBlock x:Name="txtSnapStatus" Foreground="#6C7086" FontSize="12" VerticalAlignment="Center" Margin="14,0,0,0"/>
                </StackPanel>
              </StackPanel>
            </Border>
            <Border Background="#313244" CornerRadius="8" Padding="18" Margin="0,14,0,0">
              <StackPanel>
                <TextBlock Text="APP UPDATES (GITHUB)" Foreground="#CBA6F7" FontSize="11"
                           FontWeight="SemiBold" Margin="0,0,0,4"/>
                <TextBlock x:Name="txtUpdVersion" Foreground="#CDD6F4" FontSize="13" Margin="0,0,0,4"/>
                <TextBlock Text="Checks a GitHub repository for a newer version of this dashboard. Each update is verified and the current version is backed up first."
                           Foreground="#6C7086" FontSize="11" TextWrapping="Wrap" Margin="0,0,0,14"/>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="210"/>
                    <ColumnDefinition Width="*"/>
                  </Grid.ColumnDefinitions>
                  <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                  </Grid.RowDefinitions>
                  <TextBlock Grid.Row="0" Grid.Column="0" Text="Repository (owner/name)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtUpdRepo" Grid.Row="0" Grid.Column="1" HorizontalAlignment="Left" Width="320" Margin="0,0,0,10" ToolTip="Example: mycompany/embed-dashboard"/>
                  <TextBlock Grid.Row="1" Grid.Column="0" Text="Branch" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <TextBox x:Name="txtUpdBranch" Grid.Row="1" Grid.Column="1" HorizontalAlignment="Left" Width="160" Margin="0,0,0,10"/>
                  <TextBlock Grid.Row="2" Grid.Column="0" Text="Access token (private repos only)" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <StackPanel Grid.Row="2" Grid.Column="1" Orientation="Horizontal" Margin="0,0,0,10"><PasswordBox x:Name="pwdUpdToken" Width="320"/><TextBlock x:Name="txtUpdTokenHint" Foreground="#6C7086" FontSize="11" VerticalAlignment="Center" Margin="10,0,0,0"/></StackPanel>
                  <TextBlock Grid.Row="3" Grid.Column="0" Text="Check for updates automatically" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <CheckBox x:Name="chkUpdAuto" Grid.Row="3" Grid.Column="1" Style="{StaticResource SwitchToggle}" HorizontalAlignment="Left" Margin="0,0,0,10" ToolTip="Checks at startup and every 6 hours"/>
                  <TextBlock Grid.Row="4" Grid.Column="0" Text="Install updates automatically" Foreground="#CDD6F4"
                             VerticalAlignment="Center" Margin="0,0,0,10"/>
                  <CheckBox x:Name="chkUpdInstall" Grid.Row="4" Grid.Column="1" Style="{StaticResource SwitchToggle}" HorizontalAlignment="Left" Margin="0,0,0,10" ToolTip="When on, a new version is installed and the dashboard restarts by itself"/>
                </Grid>
                <StackPanel Orientation="Horizontal" Margin="0,6,0,0">
                  <Button x:Name="btnUpdSave"    Content="Save Update Settings" Style="{StaticResource BtnPurple}" Margin="0,0,8,0"/>
                  <Button x:Name="btnUpdCheck"   Content="Check for Updates"    Style="{StaticResource BtnBlue}"   Margin="0,0,8,0"/>
                  <Button x:Name="btnUpdInstall" Content="Install Update"       Style="{StaticResource BtnGreen}"  Visibility="Collapsed"/>
                </StackPanel>
                <TextBlock x:Name="txtUpdStatus" Foreground="#6C7086" FontSize="12" TextWrapping="Wrap" Margin="0,10,0,0"/>
              </StackPanel>
            </Border>
          </StackPanel>
        </ScrollViewer>
      </TabItem>
    </TabControl>
    <!-- STATUS BAR -->
    <Border Grid.Row="2" Background="#11111B" Padding="14,0">
      <Grid>
        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
          <Ellipse x:Name="statusDot"
                   Width="8"
                   Height="8"
                   Fill="#CBA6F7"
                   Margin="0,0,6,0"/>
          <TextBlock x:Name="statusBar"
                     Foreground="#6C7086"
                     FontSize="11"
                     VerticalAlignment="Center"/>
        </StackPanel>
        <TextBlock x:Name="statusBarRight"
                   Foreground="#6C7086"
                   FontSize="11"
                   VerticalAlignment="Center"
                   HorizontalAlignment="Right"/>
      </Grid>
    </Border>
  </Grid>
</Window>
"@
# ------------------------------------------------------------
# LOAD XAML + GET CONTROLS
# ------------------------------------------------------------
$reader = New-Object System.Xml.XmlNodeReader $XAML
try   { $window = [Windows.Markup.XamlReader]::Load($reader) }
catch { Write-Error "XAML load failed: $_"; exit 1 }
function Get-Ctrl($n) { $window.FindName($n) }
$adminBadge       = Get-Ctrl 'adminBadge'
$nonAdminBadge    = Get-Ctrl 'nonAdminBadge'
$btnRefresh       = Get-Ctrl 'btnRefresh'
$btnClearHistory  = Get-Ctrl 'btnClearHistory'
$btnFilterAll     = Get-Ctrl 'btnFilterAll'
$btnFilterCore    = Get-Ctrl 'btnFilterCore'
$btnFilterApi     = Get-Ctrl 'btnFilterApi'
$btnFilterSQL     = Get-Ctrl 'btnFilterSQL'
$btnFilterRemote  = Get-Ctrl 'btnFilterRemote'
$btnStartAll      = Get-Ctrl 'btnStartAll'
$btnStopAll       = Get-Ctrl 'btnStopAll'
$btnRestartAll    = Get-Ctrl 'btnRestartAll'
$ServicePanel     = Get-Ctrl 'ServicePanel'
$HistoryGrid      = Get-Ctrl 'HistoryGrid'
$EventsGrid       = Get-Ctrl 'EventsGrid'
$ServiceSubTabs   = Get-Ctrl 'ServiceSubTabs'
$tabEvents        = Get-Ctrl 'tabEvents'
$chkEventInformation = Get-Ctrl 'chkEventInformation'
$chkEventWarning = Get-Ctrl 'chkEventWarning'
$chkEventError = Get-Ctrl 'chkEventError'
$chkEventCritical = Get-Ctrl 'chkEventCritical'
$btnRefreshEvents = Get-Ctrl 'btnRefreshEvents'
$btnClearEvents   = Get-Ctrl 'btnClearEvents'
$statRunning      = Get-Ctrl 'statRunning'
$statStopped      = Get-Ctrl 'statStopped'
$statOther        = Get-Ctrl 'statOther'
$statEvents       = Get-Ctrl 'statEvents'
$statLastScan     = Get-Ctrl 'statLastScan'
$GroupHealthPanel = Get-Ctrl 'GroupHealthPanel'
$statusBar        = Get-Ctrl 'statusBar'
$statusBarRight   = Get-Ctrl 'statusBarRight'
$statusDot        = Get-Ctrl 'statusDot'
$chkSmtpEnabled   = Get-Ctrl 'chkSmtpEnabled'
$txtSmtpServer    = Get-Ctrl 'txtSmtpServer'
$txtSmtpPort      = Get-Ctrl 'txtSmtpPort'
$chkSmtpSsl       = Get-Ctrl 'chkSmtpSsl'
$txtSmtpUser      = Get-Ctrl 'txtSmtpUser'
$pwdSmtp          = Get-Ctrl 'pwdSmtp'
$txtPwdHint       = Get-Ctrl 'txtPwdHint'
$txtSmtpFrom      = Get-Ctrl 'txtSmtpFrom'
$txtSmtpTo        = Get-Ctrl 'txtSmtpTo'
$txtSmtpThreshold = Get-Ctrl 'txtSmtpThreshold'
$txtSmtpWindow    = Get-Ctrl 'txtSmtpWindow'
$txtSmtpCooldown  = Get-Ctrl 'txtSmtpCooldown'
$btnSmtpSave      = Get-Ctrl 'btnSmtpSave'
$btnSmtpTest      = Get-Ctrl 'btnSmtpTest'
$txtSmtpStatus    = Get-Ctrl 'txtSmtpStatus'
$txtDevName       = Get-Ctrl 'txtDevName'
$btnDevAdd        = Get-Ctrl 'btnDevAdd'
$btnDevCheck      = Get-Ctrl 'btnDevCheck'
$txtDevStatus     = Get-Ctrl 'txtDevStatus'
$dgDevices        = Get-Ctrl 'dgDevices'
$btnDevConnect    = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$btnDevPing       = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$btnDevRemove     = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$btnDevDiscover   = Get-Ctrl 'btnDevDiscover'
$pnlDiscover      = Get-Ctrl 'pnlDiscover'
$btnDscScan       = Get-Ctrl 'btnDscScan'
$txtDscStatus     = Get-Ctrl 'txtDscStatus'
$chkDscRdp        = Get-Ctrl 'chkDscRdp'
$chkDscReaders    = Get-Ctrl 'chkDscReaders'
$txtDscSearch     = Get-Ctrl 'txtDscSearch'
$txtDscCount      = Get-Ctrl 'txtDscCount'
$dgDisc           = Get-Ctrl 'dgDisc'
$btnDscAdd        = Get-Ctrl 'btnDscAdd'
$btnDscIgnore     = Get-Ctrl 'btnDscIgnore'
$btnDscClose      = Get-Ctrl 'btnDscClose'
$chkDscAuto       = Get-Ctrl 'chkDscAuto'
$txtUpdVersion    = Get-Ctrl 'txtUpdVersion'
$txtUpdRepo       = Get-Ctrl 'txtUpdRepo'
$txtUpdBranch     = Get-Ctrl 'txtUpdBranch'
$pwdUpdToken      = Get-Ctrl 'pwdUpdToken'
$txtUpdTokenHint  = Get-Ctrl 'txtUpdTokenHint'
$chkUpdAuto       = Get-Ctrl 'chkUpdAuto'
$chkUpdInstall    = Get-Ctrl 'chkUpdInstall'
$btnUpdSave       = Get-Ctrl 'btnUpdSave'
$btnUpdCheck      = Get-Ctrl 'btnUpdCheck'
$btnUpdInstall    = Get-Ctrl 'btnUpdInstall'
$txtUpdStatus     = Get-Ctrl 'txtUpdStatus'
$pwdUnifiApiKey   = Get-Ctrl 'pwdUnifiApiKey'
$txtUnifiKeyHint  = Get-Ctrl 'txtUnifiKeyHint'
$txtUnifiKeyStatus = Get-Ctrl 'txtUnifiKeyStatus'
$btnUnifiKeySave  = Get-Ctrl 'btnUnifiKeySave'
$btnUnifiKeyClear = Get-Ctrl 'btnUnifiKeyClear'
$btnSnapshot      = New-Object System.Windows.Controls.Button   # top-bar Snapshot button removed in v2.22 - not on screen
$btnDevServices   = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$pnlRemote        = Get-Ctrl 'pnlRemote'
$txtRemHost       = Get-Ctrl 'txtRemHost'
$btnRemLoad       = Get-Ctrl 'btnRemLoad'
$btnRemClose      = Get-Ctrl 'btnRemClose'
$txtRemStatus     = Get-Ctrl 'txtRemStatus'
$dgRemote         = Get-Ctrl 'dgRemote'
$btnRemStart      = Get-Ctrl 'btnRemStart'
$btnRemStop       = Get-Ctrl 'btnRemStop'
$btnRemRestart    = Get-Ctrl 'btnRemRestart'
$btnRemStack      = Get-Ctrl 'btnRemStack'
$pnlRemoteAdmin   = Get-Ctrl 'pnlRemoteAdmin'
$txtAdminHost     = Get-Ctrl 'txtAdminHost'
$cmbAdminTransport = Get-Ctrl 'cmbAdminTransport'
$txtAdminStatus   = Get-Ctrl 'txtAdminStatus'
$btnAdminCheck    = Get-Ctrl 'btnAdminCheck'
$btnAdminEnableRdp = Get-Ctrl 'btnAdminEnableRdp'
$btnAdminEnableWinRm = Get-Ctrl 'btnAdminEnableWinRm'
$btnAdminLoadServices = Get-Ctrl 'btnAdminLoadServices'
$btnAdminClose    = Get-Ctrl 'btnAdminClose'
$dgAdminServices  = Get-Ctrl 'dgAdminServices'
$btnAdminStartService = Get-Ctrl 'btnAdminStartService'
$btnAdminRestartService = Get-Ctrl 'btnAdminRestartService'
$txtSnapKeep      = Get-Ctrl 'txtSnapKeep'
$txtSnapDays      = Get-Ctrl 'txtSnapDays'
$txtSqlServer     = Get-Ctrl 'txtSqlServer'
$btnSnapSave      = Get-Ctrl 'btnSnapSave'
$btnSnapOpen      = Get-Ctrl 'btnSnapOpen'
$txtSnapStatus    = Get-Ctrl 'txtSnapStatus'
$txtSqlShrinkTarget = Get-Ctrl 'txtSqlShrinkTarget'
$txtSqlLogicalLogName = Get-Ctrl 'txtSqlLogicalLogName'
$txtSqlGrowthMb = Get-Ctrl 'txtSqlGrowthMb'
$txtSqlBackupDirectory = Get-Ctrl 'txtSqlBackupDirectory'
$txtSqlFullBackupAge = Get-Ctrl 'txtSqlFullBackupAge'
$txtSqlMaintenancePlan = Get-Ctrl 'txtSqlMaintenancePlan'
$btnSqlMaintenance = Get-Ctrl 'btnSqlMaintenance'
$txtSqlMaintenanceStatus = Get-Ctrl 'txtSqlMaintenanceStatus'
$btnSqlMaintenanceSave = Get-Ctrl 'btnSqlMaintenanceSave'
$txtSqlMaintenanceSettingsStatus = Get-Ctrl 'txtSqlMaintenanceSettingsStatus'
$dbBadge          = Get-Ctrl 'dbBadge'
$tabSoftware      = Get-Ctrl 'tabSoftware'
$txtSwStation     = Get-Ctrl 'txtSwStation'
$txtSwStatus      = Get-Ctrl 'txtSwStatus'
$dgPackages       = Get-Ctrl 'dgPackages'
$btnSwCopy        = Get-Ctrl 'btnSwCopy'
$btnSwInstall     = Get-Ctrl 'btnSwInstall'
$btnSwOpen        = Get-Ctrl 'btnSwOpen'
$btnSwRemove      = Get-Ctrl 'btnSwRemove'
$txtSwLog         = Get-Ctrl 'txtSwLog'
$txtPkgName       = Get-Ctrl 'txtPkgName'
$txtPkgPath       = Get-Ctrl 'txtPkgPath'
$btnPkgBrowse     = Get-Ctrl 'btnPkgBrowse'
$txtPkgArgs       = Get-Ctrl 'txtPkgArgs'
$chkPkgFolder     = Get-Ctrl 'chkPkgFolder'
$btnPkgAdd        = Get-Ctrl 'btnPkgAdd'
$btnPkgScan       = Get-Ctrl 'btnPkgScan'
$txtSwRoot        = Get-Ctrl 'txtSwRoot'
$btnSwRootSave    = Get-Ctrl 'btnSwRootSave'
$btnDevSoftware   = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$btnDevSnapshot   = New-Object System.Windows.Controls.Button   # not on screen - triggered from the expanded device row
$pnlStationSnap   = Get-Ctrl 'pnlStationSnap'
$txtSsTitle       = Get-Ctrl 'txtSsTitle'
$txtSsStatus      = Get-Ctrl 'txtSsStatus'
$txtSsCount       = Get-Ctrl 'txtSsCount'
$btnSsRun         = Get-Ctrl 'btnSsRun'
$btnSsClose       = Get-Ctrl 'btnSsClose'
$dgSsFindings     = Get-Ctrl 'dgSsFindings'
$txtSsDetail      = Get-Ctrl 'txtSsDetail'
$btnSsCopy        = Get-Ctrl 'btnSsCopy'
$btnSsOpen        = Get-Ctrl 'btnSsOpen'
$btnSsRules       = Get-Ctrl 'btnSsRules'
$btnSsShowAll     = Get-Ctrl 'btnSsShowAll'
$txtDbVer         = Get-Ctrl 'txtDbVer'
$MainTabs         = Get-Ctrl 'MainTabs'
$tabSql           = Get-Ctrl 'tabSql'
$tabLogs          = Get-Ctrl 'tabLogs'
$txtLogStatus     = Get-Ctrl 'txtLogStatus'
$txtLogSearch     = Get-Ctrl 'txtLogSearch'
$cmbLogSeverity   = Get-Ctrl 'cmbLogSeverity'
$cmbLogTime       = Get-Ctrl 'cmbLogTime'
$btnLogFind       = Get-Ctrl 'btnLogFind'
$btnLogRefresh    = Get-Ctrl 'btnLogRefresh'
$LogProgramTabs   = Get-Ctrl 'LogProgramTabs'
$txtSqlStatus     = Get-Ctrl 'txtSqlStatus'
$btnSqlCopy       = Get-Ctrl 'btnSqlCopy'
$btnSqlRefresh    = Get-Ctrl 'btnSqlRefresh'
$txtLoginUser     = Get-Ctrl 'txtLoginUser'
$txtLoginPrefix   = Get-Ctrl 'txtLoginPrefix'
$pwdLoginHash     = Get-Ctrl 'pwdLoginHash'
$btnLoginCheck    = Get-Ctrl 'btnLoginCheck'
$btnLoginApply    = Get-Ctrl 'btnLoginApply'
$txtLoginStatus   = Get-Ctrl 'txtLoginStatus'
$txtSqlDbFull     = Get-Ctrl 'txtSqlDbFull'
$txtSqlDbSub      = Get-Ctrl 'txtSqlDbSub'
$dotBkFull        = Get-Ctrl 'dotBkFull'
$txtBkFull        = Get-Ctrl 'txtBkFull'
$dotBkDiff        = Get-Ctrl 'dotBkDiff'
$txtBkDiff        = Get-Ctrl 'txtBkDiff'
$dotBkLog         = Get-Ctrl 'dotBkLog'
$txtBkLog         = Get-Ctrl 'txtBkLog'
$txtBkPath        = Get-Ctrl 'txtBkPath'
$txtBkDefault     = Get-Ctrl 'txtBkDefault'
$btnBkOpenLast    = Get-Ctrl 'btnBkOpenLast'
$btnBkOpenDefault = Get-Ctrl 'btnBkOpenDefault'
$txtSqlLogSize    = Get-Ctrl 'txtSqlLogSize'
$txtSqlLogUsed    = Get-Ctrl 'txtSqlLogUsed'
$txtSqlDataSize   = Get-Ctrl 'txtSqlDataSize'
$txtSqlDataUsed   = Get-Ctrl 'txtSqlDataUsed'
$txtSqlRecovery   = Get-Ctrl 'txtSqlRecovery'
$txtSqlLogWait    = Get-Ctrl 'txtSqlLogWait'
$txtSqlFileWarn   = Get-Ctrl 'txtSqlFileWarn'
$txtSqlFiles      = Get-Ctrl 'txtSqlFiles'
$txtSqlEdition    = Get-Ctrl 'txtSqlEdition'
$txtSqlBuild      = Get-Ctrl 'txtSqlBuild'
$txtSqlUptime     = Get-Ctrl 'txtSqlUptime'
$txtDevEvery      = Get-Ctrl 'txtDevEvery'
$tabReaders       = Get-Ctrl 'tabReaders'
$txtRdStatus      = Get-Ctrl 'txtRdStatus'
$btnRdCopy        = Get-Ctrl 'btnRdCopy'
$btnRdRefresh     = Get-Ctrl 'btnRdRefresh'
$txtRdSwipers     = Get-Ctrl 'txtRdSwipers'
$txtRdSwipersSub  = Get-Ctrl 'txtRdSwipersSub'
$txtRdReaders     = Get-Ctrl 'txtRdReaders'
$txtRdReadersSub  = Get-Ctrl 'txtRdReadersSub'
$txtRdSts         = Get-Ctrl 'txtRdSts'
$txtRdStp         = Get-Ctrl 'txtRdStp'
$txtRdPaused      = Get-Ctrl 'txtRdPaused'
$txtRdSearch      = Get-Ctrl 'txtRdSearch'
$btnRdAll         = Get-Ctrl 'btnRdAll'
$btnRdSts         = Get-Ctrl 'btnRdSts'
$btnRdStp         = Get-Ctrl 'btnRdStp'
$chkRdRetired     = Get-Ctrl 'chkRdRetired'
$txtRdCount       = Get-Ctrl 'txtRdCount'
$dgReaders        = Get-Ctrl 'dgReaders'
$txtRdUnifiUrl    = Get-Ctrl 'txtRdUnifiUrl'
$txtRdUnifiSite   = Get-Ctrl 'txtRdUnifiSite'
$txtRdUnifiCert   = Get-Ctrl 'txtRdUnifiCert'
$chkRdUnifiInsecure = Get-Ctrl 'chkRdUnifiInsecure'
$btnRdUnifiLocal  = Get-Ctrl 'btnRdUnifiLocal'
$btnRdUnifiCert   = Get-Ctrl 'btnRdUnifiCert'
$btnRdUnifi       = Get-Ctrl 'btnRdUnifi'
$txtRdUnifiStatus = Get-Ctrl 'txtRdUnifiStatus'
$tabAps           = Get-Ctrl 'tabAps'
$txtApStatus      = Get-Ctrl 'txtApStatus'
$btnApUnifi       = Get-Ctrl 'btnApUnifi'
$btnApFileZilla   = Get-Ctrl 'btnApFileZilla'
$btnApScan        = Get-Ctrl 'btnApScan'
$btnApPing        = Get-Ctrl 'btnApPing'
$btnApCopy        = Get-Ctrl 'btnApCopy'
$txtApTotal       = Get-Ctrl 'txtApTotal'
$txtApRange       = Get-Ctrl 'txtApRange'
$txtApOnline      = Get-Ctrl 'txtApOnline'
$txtApOffline     = Get-Ctrl 'txtApOffline'
$txtApFrom        = Get-Ctrl 'txtApFrom'
$txtApTo          = Get-Ctrl 'txtApTo'
$txtApEvery       = Get-Ctrl 'txtApEvery'
$txtApUrl         = Get-Ctrl 'txtApUrl'
$btnApSave        = Get-Ctrl 'btnApSave'
$dgAps            = Get-Ctrl 'dgAps'
$btnApPingWin     = Get-Ctrl 'btnApPingWin'
$btnApForget      = Get-Ctrl 'btnApForget'
#Dev Buttons
$btnDevRemoteAdmin = New-Object System.Windows.Controls.Button   # triggered from the expanded device row
# ------------------------------------------------------------
# COLOR HELPERS + STATUS/TRAY COLOR
# ------------------------------------------------------------
function ColorBrush([string]$hex) {
    [Windows.Media.SolidColorBrush][Windows.Media.ColorConverter]::ConvertFromString($hex)
}
function Set-StatusColor {
    param([string]$state)
    switch ($state) {
        'Healthy'   { $statusDot.Fill = ColorBrush '#A6E3A1' }
        'Warning'   { $statusDot.Fill = ColorBrush '#F9E2AF' }
        'Error'     { $statusDot.Fill = ColorBrush '#F38BA8' }
        'Updating'  { $statusDot.Fill = ColorBrush '#89B4FA' }
        default     { $statusDot.Fill = ColorBrush '#CBA6F7' }
    }
}
function Set-TrayIconColor {
    param([string]$state)
    if ($state -eq $script:TrayState) { return }          # only redraw when the colour actually changes
    $color = switch ($state) {
        'Healthy'  { [System.Drawing.Color]::FromArgb(0, 200, 0) }
        'Warning'  { [System.Drawing.Color]::FromArgb(255, 200, 0) }
        'Error'    { [System.Drawing.Color]::FromArgb(255, 80, 80) }
        'Updating' { [System.Drawing.Color]::FromArgb(80, 160, 255) }
        default    { [System.Drawing.Color]::FromArgb(203, 166, 247) }
    }
    $bmp = $null; $g = $null
    try {
        $bmp = New-Object System.Drawing.Bitmap(16, 16)
        $g   = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::FromArgb(30, 30, 46))
        $brush = New-Object System.Drawing.SolidBrush($color)
        $g.FillEllipse($brush, 1, 1, 13, 13)
        $brush.Dispose()
        $hIcon = $bmp.GetHicon()
        $script:TrayIcon.Icon = [System.Drawing.Icon]::FromHandle($hIcon)
        if ($script:TrayHIcon -ne [IntPtr]::Zero) { [void][Win32.NativeIcon]::DestroyIcon($script:TrayHIcon) }   # free the old handle
        $script:TrayHIcon = $hIcon
        $script:TrayState = $state
    } catch {
        Write-Host "Tray icon error: $_"
    } finally {
        if ($g)   { $g.Dispose() }
        if ($bmp) { $bmp.Dispose() }
    }
}
function Get-StatusBrush([string]$status) {
    switch ($status) {
        'Running'      { ColorBrush '#A6E3A1' }
        'Stopped'      { ColorBrush '#F38BA8' }
        'Paused'       { ColorBrush '#F9E2AF' }
        'StartPending' { ColorBrush '#FAB387' }
        'StopPending'  { ColorBrush '#FAB387' }
        'Disabled'     { ColorBrush '#7F849C' }
        'Error'        { ColorBrush '#FAB387' }
        default        { ColorBrush '#6C7086' }
    }
}
# ------------------------------------------------------------
# SAFE SERVICE QUERY + CONTROL
# ------------------------------------------------------------
function Get-SafeServiceStatus([string]$Name) {
    try {
        $s = Get-Service -Name $Name -ErrorAction Stop
        $startType = $s.StartType.ToString()
        $status    = $s.Status.ToString()
        # Startup type check: a stopped service set to Disabled is not a failure, show it as Disabled
        if ($startType -eq 'Disabled' -and $status -eq 'Stopped') { $status = 'Disabled' }
        return [PSCustomObject]@{
            Status    = $status
            StartType = $startType
            Error     = $null
        }
    } catch {
        $notFound = ($_.FullyQualifiedErrorId -like 'NoServiceFoundForGivenName*')
        return [PSCustomObject]@{
            Status    = $(if ($notFound) { 'NotFound' } else { 'Error' })
            StartType = 'Unknown'
            Error     = $_.Exception.Message
        }
    }
}
function Get-ServiceResourceMetrics {
    $metrics = @{}
    foreach ($def in $script:ServiceDefs) {
        $metrics[$def.Name] = [PSCustomObject]@{
            CpuPercent = $null
            MemoryMB   = $null
            ReadMBps   = $null
            WriteMBps  = $null
            ProcessId  = 0
            Note       = 'Service is not running'
        }
    }
    try {
        $serviceProcesses = @(Get-CimInstance -ClassName Win32_Service |
            Where-Object { $_.Name -in $script:ServiceDefs.Name -and $_.State -eq 'Running' -and $_.ProcessId -gt 0 })
        $processIds = @($serviceProcesses.ProcessId | Sort-Object -Unique)
        if ($processIds.Count -eq 0) {
            $script:PreviousProcessSamples = @{}
            return $metrics
        }
        $filter = ($processIds | ForEach-Object { "ProcessId=$_" }) -join ' OR '
        $now = Get-Date
        $processes = @(Get-CimInstance -ClassName Win32_Process -Filter $filter)
        $nextSamples = @{}
        foreach ($process in $processes) {
            $processId = [int]$process.ProcessId
            $nextSamples[$processId] = [PSCustomObject]@{
                Time               = $now
                CpuTime100ns       = [double]$process.KernelModeTime + [double]$process.UserModeTime
                ReadTransferCount  = [double]$process.ReadTransferCount
                WriteTransferCount = [double]$process.WriteTransferCount
                MemoryMB           = [Math]::Round(([double]$process.WorkingSetSize / 1MB), 1)
                CreationDate       = [string]$process.CreationDate
            }
        }
        $processorCount = [Math]::Max(1, [Environment]::ProcessorCount)
        foreach ($service in $serviceProcesses) {
            $processId = [int]$service.ProcessId
            $processSample = $nextSamples[$processId]
            if (-not $processSample) {
                $metrics[$service.Name] = [PSCustomObject]@{
                    CpuPercent = $null; MemoryMB = $null; ReadMBps = $null; WriteMBps = $null
                    ProcessId = $processId; Note = 'Process metrics are unavailable'
                }
                continue
            }
            $previous = $script:PreviousProcessSamples[$processId]
            $cpuPercent = $null
            $readMBps = $null
            $writeMBps = $null
            if ($previous) {
                $elapsed = ($now - $previous.Time).TotalSeconds
                if ($elapsed -gt 0 -and
                    $processSample.CreationDate -eq $previous.CreationDate -and
                    $processSample.CpuTime100ns -ge $previous.CpuTime100ns -and
                    $processSample.ReadTransferCount -ge $previous.ReadTransferCount -and
                    $processSample.WriteTransferCount -ge $previous.WriteTransferCount) {
                    $cpuPercent = [Math]::Round((($processSample.CpuTime100ns - $previous.CpuTime100ns) / 10000000 / $elapsed / $processorCount) * 100, 1)
                    $readMBps = [Math]::Round((($processSample.ReadTransferCount - $previous.ReadTransferCount) / 1MB / $elapsed), 2)
                    $writeMBps = [Math]::Round((($processSample.WriteTransferCount - $previous.WriteTransferCount) / 1MB / $elapsed), 2)
                }
            }
            $metrics[$service.Name] = [PSCustomObject]@{
                CpuPercent = $cpuPercent
                MemoryMB   = $processSample.MemoryMB
                ReadMBps   = $readMBps
                WriteMBps  = $writeMBps
                ProcessId  = $processId
                Note       = if ($null -eq $cpuPercent) { 'Rates available after the next refresh' } else { '' }
            }
        }
        $script:PreviousProcessSamples = $nextSamples
    } catch {
        $errorMessage = $_.Exception.Message
        foreach ($def in $script:ServiceDefs) {
            $metrics[$def.Name] = [PSCustomObject]@{
                CpuPercent = $null; MemoryMB = $null; ReadMBps = $null; WriteMBps = $null
                ProcessId = 0; Note = "Metrics unavailable: $errorMessage"
            }
        }
    }
    return $metrics
}
function Start-ServiceSafe([string]$name) {
    try {
        $svc = Get-Service -Name $name -ErrorAction Stop
        if ($svc.StartType.ToString() -eq 'Disabled') {
            return "Error: service is Disabled - change its Startup type to Manual/Automatic first"
        }
        Start-Service -Name $name -ErrorAction Stop
        $script:ExpectedStops.Remove($name)      # it is running again, so the next stop is a real outage
        $script:RecoverySuppressed.Remove($name)
        $script:ServiceRecovery.Remove($name)
        return "Started"
    } catch {
        return "Error: $($_.Exception.Message)"
    }
}
function Stop-ServiceSafe([string]$name) {
    $script:RecoverySuppressed[$name] = $true
    $script:ServiceRecovery.Remove($name)
    try {
        $wasRunning = ((Get-Service -Name $name -ErrorAction Stop).Status -eq 'Running')
        Stop-Service -Name $name -ErrorAction Stop
        if ($wasRunning) { $script:ExpectedStops[$name] = $true }   # a stop we asked for is not an outage
        return "Stopped"
    } catch {
        return "Error: $($_.Exception.Message)"
    }
}
function Restart-ServiceSafe([string]$name) {
    try {
        $svc = Get-Service -Name $name -ErrorAction Stop
        if ($svc.StartType.ToString() -eq 'Disabled') {
            return "Error: service is Disabled - change its Startup type to Manual/Automatic first"
        }
        if ($svc.Status -eq 'Running') { $script:ExpectedStops[$name] = $true }   # our own stop is not an outage
        Restart-Service -Name $name -Force -ErrorAction Stop
        $script:ExpectedStops.Remove($name)      # back up, so the next stop is a real outage
        $script:RecoverySuppressed.Remove($name)
        $script:ServiceRecovery.Remove($name)
        return "Restarted"
    } catch {
        return "Error: $($_.Exception.Message)"
    }
}
function Build-ServiceRows {
    $ServicePanel.Children.Clear()
    $script:ServiceRows = @{}
    foreach ($def in $script:ServiceDefs) {
        $card = New-Object Windows.Controls.Border
        $card.Background   = ColorBrush '#313244'
        $card.CornerRadius = New-Object Windows.CornerRadius(8)
        $card.Margin       = New-Object Windows.Thickness(0, 0, 0, 8)
        $card.Padding      = New-Object Windows.Thickness(16, 12, 16, 12)
        $card.Tag          = $def.Group
        $grid = New-Object Windows.Controls.Grid
        # Columns: Dot | Info | Metrics | Status | Restart | Toggle
        foreach ($w in @('Auto', '*', 'Auto', 'Auto', 'Auto', 'Auto')) {
            $cd = New-Object Windows.Controls.ColumnDefinition
            $cd.Width = if ($w -eq '*') {
                New-Object Windows.GridLength(1, [Windows.GridUnitType]::Star)
            } else { [Windows.GridLength]::Auto }
            $grid.ColumnDefinitions.Add($cd)
        }
        # Status dot
        $dot = New-Object Windows.Shapes.Ellipse
        $dot.Width  = 12
        $dot.Height = 12
        $dot.Fill   = ColorBrush '#6C7086'
        $dot.Margin = New-Object Windows.Thickness(0,0,14,0)
        $dot.VerticalAlignment = 'Center'
        [Windows.Controls.Grid]::SetColumn($dot, 0)
        # Info stack
        $infoStack = New-Object Windows.Controls.StackPanel
        $infoStack.VerticalAlignment = 'Center'
        [Windows.Controls.Grid]::SetColumn($infoStack, 1)
        $nameRow = New-Object Windows.Controls.StackPanel
        $nameRow.Orientation = 'Horizontal'
        $dispTb = New-Object Windows.Controls.TextBlock
        $dispTb.Text       = $def.Display
        $dispTb.FontSize   = 14
        $dispTb.FontWeight = 'SemiBold'
        $dispTb.Foreground = ColorBrush '#CDD6F4'
        $dispTb.Margin     = New-Object Windows.Thickness(0,0,8,0)
        $grpBadge = New-Object Windows.Controls.Border
        $grpBadge.Background   = ColorBrush '#45475A'
        $grpBadge.CornerRadius = New-Object Windows.CornerRadius(4)
        $grpBadge.Padding      = New-Object Windows.Thickness(6,1,6,1)
        $grpTb = New-Object Windows.Controls.TextBlock
        $grpTb.Text       = $def.Group
        $grpTb.FontSize   = 10
        $grpTb.Foreground = ColorBrush '#89B4FA'
        $grpBadge.Child   = $grpTb
        $nameRow.Children.Add($dispTb)   | Out-Null
        $nameRow.Children.Add($grpBadge) | Out-Null
        $svcTb = New-Object Windows.Controls.TextBlock
        $svcTb.Text       = "$($def.Name)  |  Startup: checking..."
        $svcTb.FontSize   = 11
        $svcTb.Foreground = ColorBrush '#6C7086'
        $svcTb.Margin     = New-Object Windows.Thickness(0,2,0,0)
        $infoStack.Children.Add($nameRow) | Out-Null
        $infoStack.Children.Add($svcTb)   | Out-Null
        $metricsTb = New-Object Windows.Controls.TextBlock
        $metricsTb.Text = 'CPU --  MEM --  Disk R/W --'
        $metricsTb.FontSize = 11
        $metricsTb.Foreground = ColorBrush '#A6ADC8'
        $metricsTb.VerticalAlignment = 'Center'
        $metricsTb.Margin = New-Object Windows.Thickness(12,0,16,0)
        $metricsTb.ToolTip = 'Process-level metrics: CPU is a share of total system capacity, memory is working set, and disk is read/write I/O rate. Services sharing a process show the same values. Rates need two refresh samples.'
        [Windows.Controls.Grid]::SetColumn($metricsTb, 2)
        # Status text
        $statusTb = New-Object Windows.Controls.TextBlock
        $statusTb.FontSize   = 12
        $statusTb.Foreground = ColorBrush '#6C7086'
        $statusTb.VerticalAlignment = 'Center'
        $statusTb.HorizontalAlignment = 'Right'
        $statusTb.Margin = New-Object Windows.Thickness(0,0,16,0)
        [Windows.Controls.Grid]::SetColumn($statusTb, 3)
        # Restart button (this service only)
        $btnRst = New-Object Windows.Controls.Button
        $btnRst.Style     = $window.FindResource('BtnYellow')
        $btnRst.Content   = [string][char]0x21BA + '  Restart'
        $btnRst.Tag       = $def.Name
        $btnRst.Margin    = New-Object Windows.Thickness(0,0,14,0)
        $btnRst.VerticalAlignment = 'Center'
        $btnRst.ToolTip   = "Restart $($def.Display) only"
        $btnRst.IsEnabled = $script:IsAdmin
        if ($def['MonitorOnly']) { $btnRst.Visibility = [System.Windows.Visibility]::Collapsed }
        [Windows.Controls.Grid]::SetColumn($btnRst, 4)
        $btnRst.Add_Click({
            $n = [string]$this.Tag
            $d = $script:ServiceRows[$n].Def
            if ($script:ServiceRecoveryJobs.ContainsKey($n)) {
                $statusBar.Text = "Automatic recovery of $($d.Display) is still running; try again when it finishes."
                return
            }
            $statusBar.Text = "Restarting $($d.Display)..."
            $window.Cursor  = [System.Windows.Input.Cursors]::Wait
            $window.Dispatcher.Invoke([Action]{}, [System.Windows.Threading.DispatcherPriority]::Render)
            try {
                $res = Restart-ServiceSafe $n
                Add-HistoryEntry -ServiceName $d.Display -Group $d.Group -OldStatus '' -NewStatus 'Restart' -Note $res
                $script:ServiceCache[$n] = Get-SafeServiceStatus $n
                Update-ServiceRow $n
                Refresh-Summary
                $statusBar.Text = "$($d.Display): $res"
            } finally {
                $window.Cursor = $null
            }
        })
        # Monitor on/off switch
        $chk = New-Object Windows.Controls.CheckBox
        $chk.Style     = $window.FindResource('SwitchToggle')
        $chk.Tag       = $def.Name
        $chk.IsChecked = -not $script:DisabledServices.ContainsKey($def.Name)
        $chk.ToolTip   = if ($def['MonitorOnly']) { 'On = monitored only; automatic recovery is disabled' } else { 'On = monitored, included in Start/Stop/Restart All, and automatically recovered after an unexpected stop' }
        [Windows.Controls.Grid]::SetColumn($chk, 5)
        $chk.Add_Click({
            $n = [string]$this.Tag
            $d = $script:ServiceRows[$n].Def
            if ($this.IsChecked) { $script:DisabledServices.Remove($n); $label = 'Monitoring On' }
            else {
                $script:DisabledServices[$n] = $true
                $script:ServiceRecovery.Remove($n)
                $label = 'Monitoring Off'
            }
            Save-Config
            Add-HistoryEntry -ServiceName $d.Display -Group $d.Group -OldStatus '' -NewStatus $label -Note 'Toggled by user'
            Update-ServiceRow $n
            Refresh-Summary
        })
        # Add elements to grid
        $grid.Children.Add($dot)       | Out-Null
        $grid.Children.Add($infoStack) | Out-Null
        $grid.Children.Add($metricsTb) | Out-Null
        $grid.Children.Add($statusTb)  | Out-Null
        $grid.Children.Add($btnRst)    | Out-Null
        $grid.Children.Add($chk)       | Out-Null
        # Add card to panel
        $card.Child = $grid
        $ServicePanel.Children.Add($card) | Out-Null
        $script:ServiceRows[$def.Name] = [PSCustomObject]@{
            Card     = $card
            Dot      = $dot
            MetricsTb = $metricsTb
            StatusTb = $statusTb
            NoteTb   = $svcTb
            Toggle   = $chk
            Restart  = $btnRst
            Def      = $def
        }
    }
}
# ------------------------------------------------------------
# HISTORY + SUMMARY
# ------------------------------------------------------------
$HistoryGrid.ItemsSource = $script:HistoryList
$EventsGrid.ItemsSource = $script:EventList
function Update-EventsGridFilter {
    $visibleLevels = @()
    if ([bool]$chkEventInformation.IsChecked) { $visibleLevels += 'Information' }
    if ([bool]$chkEventWarning.IsChecked) { $visibleLevels += 'Warning' }
    if ([bool]$chkEventError.IsChecked) { $visibleLevels += 'Error' }
    if ([bool]$chkEventCritical.IsChecked) { $visibleLevels += 'Critical' }
    $EventsGrid.ItemsSource = @($script:EventList | Where-Object {
        $_.Level -in $visibleLevels
    })
}
function Add-HistoryEntry {
    param(
        [string]$ServiceName,
        [string]$Group,
        [string]$OldStatus,
        [string]$NewStatus,
        [string]$Note
    )
    $entry = [PSCustomObject]@{
        Time        = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
        ServiceName = $ServiceName
        Group       = $Group
        OldStatus   = $OldStatus
        NewStatus   = $NewStatus
        Note        = $Note
    }
    $script:HistoryList.Insert(0, $entry)
    $statEvents.Text = [string]$script:HistoryList.Count
    # Also keep a daily CSV so history survives a dashboard restart or update
    try {
        if (-not (Test-Path -LiteralPath $script:HistoryDir)) { New-Item -ItemType Directory -Path $script:HistoryDir -Force | Out-Null }
        $csv = Join-Path $script:HistoryDir ('History_{0}.csv' -f (Get-Date).ToString('yyyy-MM-dd'))
        $entry | Export-Csv -Path $csv -Append -NoTypeInformation -Encoding UTF8
    } catch {}
}
function Load-History {
    $script:HistoryList.Clear()
    if (-not (Test-Path -LiteralPath $script:HistoryDir)) {
        $statEvents.Text = '0'
        return
    }
    $entries = New-Object 'System.Collections.Generic.List[PSObject]'
    $files = @(Get-ChildItem -LiteralPath $script:HistoryDir -Filter 'History_*.csv' -File -ErrorAction SilentlyContinue)
    foreach ($file in $files) {
        try {
            foreach ($row in @(Import-Csv -LiteralPath $file.FullName -ErrorAction Stop)) {
                $entryTime = [datetime]::MinValue
                $validTime = [datetime]::TryParseExact(
                    [string]$row.Time,
                    'yyyy-MM-dd HH:mm:ss',
                    [Globalization.CultureInfo]::InvariantCulture,
                    [Globalization.DateTimeStyles]::None,
                    [ref]$entryTime
                )
                if (-not $validTime) { continue }
                $entries.Add([PSCustomObject]@{
                    SortTime    = $entryTime
                    Time        = [string]$row.Time
                    ServiceName = [string]$row.ServiceName
                    Group       = [string]$row.Group
                    OldStatus   = [string]$row.OldStatus
                    NewStatus   = [string]$row.NewStatus
                    Note        = [string]$row.Note
                })
            }
        } catch {
            $statusBar.Text = "Could not load history from $($file.Name): $($_.Exception.Message)"
        }
    }
    foreach ($entry in @($entries | Sort-Object SortTime -Descending)) {
        $script:HistoryList.Add([PSCustomObject]@{
            Time        = $entry.Time
            ServiceName = $entry.ServiceName
            Group       = $entry.Group
            OldStatus   = $entry.OldStatus
            NewStatus   = $entry.NewStatus
            Note        = $entry.Note
        })
    }
    $statEvents.Text = [string]$script:HistoryList.Count
}
function Get-ServiceEvents {
    param([int]$Hours = 24, [int]$MaxEvents = 200)
    try {
        $serviceNames = foreach ($service in $script:ServiceDefs) {
            $installedService = Get-Service -Name $service.Name -ErrorAction SilentlyContinue
            $installedDisplay = if ($installedService) { $installedService.DisplayName } else { $null }
            [PSCustomObject]@{
                Display = $service.Display
                Names   = @($service.Name, $service.Display, $installedDisplay) | Where-Object { $_ }
            }
        }
        Get-WinEvent -FilterHashtable @{
            LogName      = 'System'
            ProviderName = 'Service Control Manager'
            StartTime    = (Get-Date).AddHours(-$Hours)
        } -ErrorAction Stop | ForEach-Object {
            $eventRecord = $_
            $matchedService = $null
            $eventService = if ($eventRecord.Properties.Count -gt 0) { [string]$eventRecord.Properties[0].Value } else { '' }
            foreach ($service in $serviceNames) {
                if (@($service.Names | Where-Object {
                    $eventService -eq $_ -or $eventRecord.Message -match [regex]::Escape($_)
                }).Count -gt 0) {
                    $matchedService = $service.Display
                    break
                }
            }
            $level = switch ($eventRecord.Level) {
                1 { 'Critical' }
                2 { 'Error' }
                3 { 'Warning' }
                4 { 'Information' }
                default { $eventRecord.LevelDisplayName }
            }
            if ($matchedService -and $level -in @('Information', 'Warning', 'Error', 'Critical')) {
                [PSCustomObject]@{
                    Time        = $eventRecord.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss')
                    Level       = $level
                    EventId     = $eventRecord.Id
                    Source      = $eventRecord.ProviderName
                    Service     = $matchedService
                    Message     = ($eventRecord.Message -replace "`r", ' ' -replace "`n", ' ')
                    FullMessage = $eventRecord.Message
                }
            }
        } | Select-Object -First $MaxEvents
    } catch {
        if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound,*') { return @() }
        throw
    }
}
function Refresh-EventsGrid {
    $script:EventList.Clear()
    foreach ($event in @(Get-ServiceEvents)) { $script:EventList.Add($event) }
    Update-EventsGridFilter
}
foreach ($levelFilter in @($chkEventInformation, $chkEventWarning, $chkEventError, $chkEventCritical)) {
    $levelFilter.Add_Click({ Update-EventsGridFilter })
}
function Invoke-EventsRefresh {
    try {
        Refresh-EventsGrid
        $statusBar.Text = "Event list refreshed: $($script:EventList.Count) matching events in the last 24 hours."
    } catch {
        $statusBar.Text = "Could not refresh event list: $($_.Exception.Message)"
    }
}
$ServiceSubTabs.Add_SelectionChanged({
    if ($_.OriginalSource -eq $ServiceSubTabs -and $tabEvents.IsSelected) { Invoke-EventsRefresh }
})
$btnRefreshEvents.Add_Click({ Invoke-EventsRefresh })
$btnClearEvents.Add_Click({
    $script:EventList.Clear()
    Update-EventsGridFilter
    $statusBar.Text = 'Event view cleared.'
})
function Refresh-Summary {
    $running = 0
    $stopped = 0
    $other   = 0
    $disabled = 0
    foreach ($def in $script:ServiceDefs) {
        if (Test-Skipped $def.Name) { continue }
        $st = $script:ServiceCache[$def.Name]
        if (-not $st) { $st = Get-SafeServiceStatus $def.Name }
        switch ($st.Status) {
            'Running' { $running++ }
            'Stopped' { $stopped++ }
            'Disabled' { $disabled++ }
            default   { $other++ }
        }
    }
    $statRunning.Text  = [string]$running
    $statStopped.Text  = [string]$stopped
    $statOther.Text    = [string]$other
    $statLastScan.Text = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    if ($stopped -gt 0) {
        Set-StatusColor 'Warning'
        Set-TrayIconColor 'Warning'
        $statusBar.Text = "Some services are stopped."
    }
    elseif ($other -gt 0) {
        Set-StatusColor 'Error'
        Set-TrayIconColor 'Error'
        $statusBar.Text = "Some services are in non-standard state."
    }
    else {
        Set-StatusColor 'Healthy'
        Set-TrayIconColor 'Healthy'
        $statusBar.Text = "All services healthy."
    }
    if ($disabled -gt 0) { $statusBar.Text += " ($disabled disabled)" }
    if ($script:AutoOff.Count -gt 0) { $statusBar.Text += " ($($script:AutoOff.Count) not installed)" }
    $statusBarRight.Text = "Last scan: $($statLastScan.Text)"
    $GroupHealthPanel.Items.Clear()
    foreach ($group in ($script:ServiceDefs.Group | Sort-Object -Unique)) {
        $defs = @($script:ServiceDefs | Where-Object { $_.Group -eq $group -and -not (Test-Skipped $_.Name) })
        $gRunning = 0
        $gTotal   = $defs.Count
        foreach ($d in $defs) {
            $st = $script:ServiceCache[$d.Name]
            if (-not $st) { $st = Get-SafeServiceStatus $d.Name }
            if ($st.Status -eq 'Running') { $gRunning++ }
        }
        $tb = New-Object Windows.Controls.TextBlock
        $tb.Text = if ($gTotal -eq 0) { "${group}: monitoring off" } else { "${group}: ${gRunning} / ${gTotal} running" }
        $tb.Foreground = ColorBrush '#CDD6F4'
        $tb.Margin = New-Object Windows.Thickness(0,2,0,2)
        $GroupHealthPanel.Items.Add($tb) | Out-Null
    }
}
# ------------------------------------------------------------
# EMAIL ALERTS (SMTP)
# ------------------------------------------------------------
function Get-SmtpSecurePassword {
    $enc = [string]$script:SmtpConfig['PasswordEnc']
    if (-not $enc) { return $null }
    try { return (ConvertTo-SecureString $enc) } catch { return $null }   # fails if saved by another user/machine
}
# Returns $null on success, or an error message
function Send-SmtpMessage {
    param([string]$Subject, [string]$Body)
    $c = $script:SmtpConfig
    $msg    = $null
    $client = $null
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $msg = New-Object System.Net.Mail.MailMessage
        $msg.From = New-Object System.Net.Mail.MailAddress([string]$c['From'])
        foreach ($addr in ([string]$c['To'] -split '[;,]')) {
            if ($addr.Trim()) { $msg.To.Add($addr.Trim()) }
        }
        $msg.Subject = $Subject
        $msg.Body    = $Body
        $client = New-Object System.Net.Mail.SmtpClient([string]$c['Server'], [int]$c['Port'])
        $client.EnableSsl = [bool]$c['UseSsl']
        $client.Timeout   = 10000
        if ([string]$c['Username']) {
            $secure = Get-SmtpSecurePassword
            if (-not $secure) { return 'Saved password could not be read - re-enter it and save again.' }
            $client.UseDefaultCredentials = $false
            $client.Credentials = New-Object System.Net.NetworkCredential([string]$c['Username'], $secure)
        }
        $client.Send($msg)
        return $null
    } catch {
        $ex = $_.Exception
        $m  = $ex.Message
        if ($ex.InnerException) { $m += ' - ' + $ex.InnerException.Message }
        return $m
    } finally {
        if ($msg)    { $msg.Dispose() }
        if ($client) { $client.Dispose() }
    }
}
# Called when a service that was Running is found offline (and we did not stop it ourselves)
function Register-OfflineEvent {
    param($Def, [string]$NewStatus)
    $c      = $script:SmtpConfig
    $now    = Get-Date
    $cutoff = $now.AddMinutes(-[int]$c['WindowMinutes'])
    $prev   = @()
    if ($script:OfflineEvents.ContainsKey($Def.Name)) {
        $prev = @($script:OfflineEvents[$Def.Name] | Where-Object { $_ -ge $cutoff })
    }
    $events = @($prev) + @($now)
    $script:OfflineEvents[$Def.Name] = $events

    if (-not [bool]$c['Enabled']) { return }
    if ($events.Count -lt [int]$c['Threshold']) { return }
    if ($script:LastAlertSent.ContainsKey($Def.Name)) {
        $mins = ($now - $script:LastAlertSent[$Def.Name]).TotalMinutes
        if ($mins -lt [int]$c['CooldownMinutes']) { return }
    }
    $subject = "[EMBED] $($Def.Display) went offline $($events.Count) times in $($c['WindowMinutes']) min ($env:COMPUTERNAME)"
    $lines = @(
        "EMBED Services Dashboard alert",
        "",
        "Server:          $env:COMPUTERNAME",
        "Service:         $($Def.Display) ($($Def.Name))",
        "Current status:  $NewStatus",
        "Offline events:  $($events.Count) in the last $($c['WindowMinutes']) minutes (alert threshold: $($c['Threshold']))",
        "",
        "Went offline at:"
    )
    foreach ($e in $events) { $lines += ("  - " + $e.ToString('yyyy-MM-dd HH:mm:ss')) }
    $recent = @($script:HistoryList | Where-Object { $_.ServiceName -eq $Def.Display } | Select-Object -First 8)
    if ($recent.Count -gt 0) {
        $lines += ""
        $lines += "Recent history for this service:"
        foreach ($h in $recent) {
            $lines += ("  {0}   {1} -> {2}   {3}" -f $h.Time, $h.OldStatus, $h.NewStatus, $h.Note)
        }
    }
    $lines += ""
    $lines += "Check the service logs and Windows Event Viewer on this server for the underlying cause."
    $err = Send-SmtpMessage -Subject $subject -Body ($lines -join "`r`n")
    if ($err) {
        Add-HistoryEntry -ServiceName $Def.Display -Group $Def.Group -OldStatus '' -NewStatus 'Alert Failed' -Note $err
    } else {
        $script:LastAlertSent[$Def.Name] = $now
        Add-HistoryEntry -ServiceName $Def.Display -Group $Def.Group -OldStatus '' -NewStatus 'Alert Sent' -Note "Email to $($c['To'])"
    }
}
# ------------------------------------------------------------
# DEVICES (RDP / IP CHECKER)
# ------------------------------------------------------------
$dgDevices.ItemsSource = $script:Devices
function Save-AllConfig { Save-Config }
function New-DeviceObject([string]$Name, [string]$LastIP, [string]$LastSeen) {
    [PSCustomObject]@{
        Name        = $Name
        Status      = 'Not checked'
        CurrentIP   = ''
        LastKnownIP = $LastIP
        LastSeen    = $LastSeen
        Detail      = ''
    }
}
# Runs in a background runspace so the window never freezes.
# Per device: look up the name, then ping + test the RDP port (3389) on the IP that was found.
# If the name does not resolve, the last known IP is tried instead.
$script:DeviceScanScript = {
    param($targets)
    $rdpPort = 3389
    $dns = @{}
    foreach ($t in $targets) {
        try { $dns[$t.Name] = [System.Net.Dns]::GetHostAddressesAsync($t.Name) } catch { $dns[$t.Name] = $null }
    }
    $dnsTasks = @($dns.Values | Where-Object { $_ })
    if ($dnsTasks.Count -gt 0) {
        try { [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$dnsTasks, 4000) } catch {}
    }
    $probes = @()
    foreach ($t in $targets) {
        $resolved = ''
        $task = $dns[$t.Name]
        if ($task -and $task.Status -eq 'RanToCompletion') {
            $v4 = @($task.Result | Where-Object { $_.AddressFamily -eq 'InterNetwork' })
            if ($v4.Count -gt 0) { $resolved = $v4[0].ToString() }
        }
        $probeIp = $resolved
        if (-not $probeIp) { $probeIp = [string]$t.LastIP }
        $p = @{ Name = $t.Name; Resolved = $resolved; ProbeIp = $probeIp; Ping = $null; Tcp = $null; Client = $null }
        if ($probeIp) {
            try { $p.Ping = (New-Object System.Net.NetworkInformation.Ping).SendPingAsync($probeIp, 1500) } catch {}
            try { $p.Client = New-Object System.Net.Sockets.TcpClient; $p.Tcp = $p.Client.ConnectAsync($probeIp, $rdpPort) } catch {}
        }
        $probes += $p
    }
    $probeTasks = @()
    foreach ($p in $probes) {
        if ($p.Ping) { $probeTasks += $p.Ping }
        if ($p.Tcp)  { $probeTasks += $p.Tcp }
    }
    if ($probeTasks.Count -gt 0) {
        try { [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$probeTasks, 3000) } catch {}
    }
    foreach ($p in $probes) {
        $pingOk  = $false
        $rdpOpen = $false
        if ($p.Ping -and $p.Ping.Status -eq 'RanToCompletion') { $pingOk = ($p.Ping.Result.Status -eq 'Success') }
        if ($p.Tcp  -and $p.Tcp.Status  -eq 'RanToCompletion') { $rdpOpen = [bool]$p.Client.Connected }
        if ($p.Client) { try { $p.Client.Close() } catch {} }
        $responding = ($pingOk -or $rdpOpen)
        if ($p.Resolved) {
            if ($rdpOpen) {
                $status = 'Online'
                $detail = 'Ping and RDP OK'
                if (-not $pingOk) { $detail = 'RDP OK (ping blocked)' }
            } elseif ($pingOk) {
                $status = 'Online (no RDP)'
                $detail = 'Answers ping, but RDP port 3389 is closed'
            } else {
                $status = 'Offline'
                $detail = "No reply from $($p.Resolved)"
            }
        } elseif ($p.ProbeIp) {
            if ($responding) {
                $status = 'Online (no DNS)'
                $detail = "Name did not resolve, but last known IP $($p.ProbeIp) answers"
            } else {
                $status = 'Offline'
                $detail = "Name did not resolve and last known IP $($p.ProbeIp) is not answering"
            }
        } else {
            $status = 'Unresolved'
            $detail = 'Name did not resolve and no IP is stored yet'
        }
        [PSCustomObject]@{
            Name = $p.Name; Status = $status; Detail = $detail
            ResolvedIP = $p.Resolved; ProbeIP = $p.ProbeIp; Responding = $responding
        }
    }
}
function Start-DeviceScan {
    if ($script:DeviceScan) { return $false }          # a check is already running
    if ($script:Devices.Count -eq 0) { return $false }
    try {
        $targets = @($script:Devices | ForEach-Object { @{ Name = $_.Name; LastIP = $_.LastKnownIP } })
        $rs = [runspacefactory]::CreateRunspace()
        $rs.Open()
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddScript($script:DeviceScanScript.ToString()).AddArgument($targets)
        $script:DeviceScan = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $txtDevStatus.Text = 'Checking devices...'
        return $true
    } catch {
        $script:DeviceScan = $null
        $txtDevStatus.Text = "Could not start device check: $($_.Exception.Message)"
        return $false
    }
}
function Complete-DeviceScan {
    $scan = $script:DeviceScan
    $script:DeviceScan = $null
    $results = @()
    try { $results = @($scan.PS.EndInvoke($scan.Handle)) }
    catch { $txtDevStatus.Text = "Device check failed: $($_.Exception.Message)"; return }
    finally { try { $scan.PS.Dispose(); $scan.RS.Close(); $scan.RS.Dispose() } catch {} }
    $needSave = $false
    $now = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    foreach ($r in $results) {
        $dev = $script:Devices | Where-Object { $_.Name -eq $r.Name } | Select-Object -First 1
        if (-not $dev) { continue }                    # removed while the check was running
        $wasChecked = ($dev.Status -ne 'Not checked')
        $wasOnline  = ($dev.Status -like 'Online*')
        $isOnline   = ($r.Status -like 'Online*')
        $dev.Status    = $r.Status
        $dev.CurrentIP = [string]$r.ResolvedIP
        $dev.Detail    = $r.Detail
        if ($r.Responding) {
            $dev.LastSeen = $now
            if ($r.ResolvedIP -and $dev.LastKnownIP -ne $r.ResolvedIP) {
                $dev.LastKnownIP = $r.ResolvedIP       # remember the IP so we can still ping it if the device drops off
                $needSave = $true
            }
        }
        if ($wasChecked -and ($wasOnline -ne $isOnline)) {
            $was = 'Offline'; if ($wasOnline) { $was = 'Online' }
            $now2 = 'Offline'; if ($isOnline) { $now2 = 'Online' }
            Add-HistoryEntry -ServiceName $dev.Name -Group 'Device' -OldStatus $was -NewStatus $now2 -Note $r.Detail
            $needSave = $true                          # also stores Last seen at the moment it dropped
        }
    }
    $dgDevices.Items.Refresh()
    if ($needSave) { Save-AllConfig }
    $txtDevStatus.Text = "Last check: $((Get-Date).ToString('HH:mm:ss'))"
}
function Get-DeviceTarget($dev) {
    if ($dev.CurrentIP)   { return [string]$dev.CurrentIP }
    if ($dev.LastKnownIP) { return [string]$dev.LastKnownIP }
    return [string]$dev.Name
}
function Add-DeviceFromUi {
    $name = $txtDevName.Text.Trim()
    if (-not $name) { return }
    if ($name -notmatch '^[A-Za-z0-9._-]+$') { $txtDevStatus.Text = 'Use letters, numbers, dots, dashes or underscores only.'; return }
    if (@($script:Devices | Where-Object { $_.Name -eq $name }).Count -gt 0) { $txtDevStatus.Text = "$name is already in the list."; return }
    $script:Devices.Add((New-DeviceObject $name '' ''))
    $txtDevName.Clear()
    Save-AllConfig
    $txtDevStatus.Text = "Added $name"
    [void](Start-DeviceScan)
}
$btnDevAdd.Add_Click({ Add-DeviceFromUi })
$txtDevName.Add_KeyDown({ if ($_.Key -eq 'Return') { Add-DeviceFromUi } })
$btnDevCheck.Add_Click({
    if ($script:Devices.Count -eq 0) { $txtDevStatus.Text = 'Add a device first.'; return }
    if (-not (Start-DeviceScan)) { $txtDevStatus.Text = 'A check is already running...' }
})
# Connect (RDP): find the signed-in Windows session on the device (WMI over DCOM, needs admin on the device),
# then join that session with Remote Desktop shadowing so the user is NOT signed out or locked.
# Nobody signed in -> normal Remote Desktop session. Lookup failed -> ask before a normal session.
$script:RdpJob = $null
$script:RdpScript = {
    param($target)
    Add-Type -AssemblyName System.Management
    $o = [ordered]@{ Ok = $false; Error = ''; Target = $target; Sessions = @() }
    try {
        $reach = $false
        $tc = New-Object System.Net.Sockets.TcpClient
        try { $t = $tc.ConnectAsync($target, 135); if ($t.Wait(2500) -and $tc.Connected) { $reach = $true } } catch {} finally { $tc.Close() }
        if (-not $reach) { throw 'No answer on port 135 (remote management)' }
        $co = New-Object System.Management.ConnectionOptions
        $co.Impersonation    = [System.Management.ImpersonationLevel]::Impersonate
        $co.EnablePrivileges = $true
        $co.Timeout          = [TimeSpan]::FromSeconds(15)
        $scope = New-Object System.Management.ManagementScope("\\$target\root\cimv2", $co)
        $scope.Connect()
        $eo = New-Object System.Management.EnumerationOptions
        $eo.Timeout = [TimeSpan]::FromSeconds(15)
        $q  = New-Object System.Management.ObjectQuery("SELECT * FROM Win32_Process WHERE Name = 'explorer.exe'")
        $seen = @{}
        foreach ($p in (New-Object System.Management.ManagementObjectSearcher($scope, $q, $eo)).Get()) {
            $sid = [int]$p['SessionId']
            if ($sid -le 0 -or $seen.ContainsKey($sid)) { continue }
            $seen[$sid] = $true
            $user = ''
            try { $w = $p.InvokeMethod('GetOwner', $null, $null); if ($w['User']) { $user = "$($w['Domain'])\$($w['User'])" } } catch {}
            $o.Sessions += [PSCustomObject]@{ Id = $sid; User = $user }
        }
        $o.Ok = $true
    } catch {
        $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }
        $o.Error = $e.Message
    }
    [PSCustomObject]$o
}
$btnDevConnect.Add_Click({
    $dev = $dgDevices.SelectedItem
    if (-not $dev) { $txtDevStatus.Text = 'Select a device first.'; return }
    if ($script:RdpJob) { $txtDevStatus.Text = 'Still checking the last device...'; return }
    if ($dev.Status -eq 'Offline' -or $dev.Status -eq 'Unresolved') {
        $ans = [System.Windows.MessageBox]::Show("$($dev.Name) looks offline. Try connecting anyway?", 'Remote Desktop', 'YesNo', 'Question')
        if ($ans -ne 'Yes') { return }
    }
    $target = Get-DeviceTarget $dev
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:RdpScript.ToString()).AddArgument([string]$target)
        $script:RdpJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Name = [string]$dev.Name }
        $txtDevStatus.Text = "Checking who is signed in on $($dev.Name)..."
    } catch {
        $script:RdpJob = $null
        $txtDevStatus.Text = "Could not start: $($_.Exception.Message)"
    }
})
function Complete-RdpConnect {
    $job = $script:RdpJob
    $script:RdpJob = $null
    $r = $null
    try     { $r = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $r = [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message; Target = ''; Sessions = @() } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $r -or -not $r.Target) { $txtDevStatus.Text = "Remote Desktop: the check returned nothing for $($job.Name)."; return }
    $t = [string]$r.Target
    if (-not $r.Ok) {
        $ans = [System.Windows.MessageBox]::Show(
            "Could not see who is signed in on $($job.Name):`r`n$($r.Error)`r`n`r`nOpen a normal Remote Desktop session instead?`r`nThis can sign out or lock the person using that PC.",
            'Remote Desktop', 'YesNo', 'Warning')
        if ($ans -eq 'Yes') { Start-Process -FilePath 'mstsc.exe' -ArgumentList "/v:$t"; $txtDevStatus.Text = "Normal Remote Desktop opened to $($job.Name)." }
        else { $txtDevStatus.Text = "Remote Desktop cancelled for $($job.Name)." }
        return
    }
    $sessions = @($r.Sessions | Sort-Object Id)
    if ($sessions.Count -eq 0) {
        Start-Process -FilePath 'mstsc.exe' -ArgumentList "/v:$t"
        $txtDevStatus.Text = "Nobody is signed in on $($job.Name) - opened a normal Remote Desktop session."
        return
    }
    $s = $sessions[0]
    Start-Process -FilePath 'mstsc.exe' -ArgumentList "/v:$t /shadow:$($s.Id) /control"
    $who  = if ($s.User) { $s.User } else { "session $($s.Id)" }
    $more = if ($sessions.Count -gt 1) { " ($($sessions.Count) people signed in - joined the first)" } else { '' }
    $txtDevStatus.Text = "Joining $who on $($job.Name) without signing them out. They may be asked to allow it.$more"
}
$btnDevPing.Add_Click({
    $dev = $dgDevices.SelectedItem
    if (-not $dev) { $txtDevStatus.Text = 'Select a device first.'; return }
    Start-Process -FilePath 'cmd.exe' -ArgumentList "/k ping -t $(Get-DeviceTarget $dev)"
})
$btnDevRemove.Add_Click({
    $dev = $dgDevices.SelectedItem
    if (-not $dev) { $txtDevStatus.Text = 'Select a device first.'; return }
    $ans = [System.Windows.MessageBox]::Show("Remove $($dev.Name) from the list?", 'Remove device', 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }
    [void]$script:Devices.Remove($dev)
    Save-AllConfig
    $txtDevStatus.Text = 'Device removed.'
})
# ------------------------------------------------------------
# DISCOVER (find PCs on this server's network)
# ------------------------------------------------------------
$dgDisc.ItemsSource = $script:DiscList
# Runs in a background runspace. Pings and tests the RDP port (3389) on every address of each local network
# (never more than 254 addresses per network), looks up names, and reads the GURU reader / cash device IPs
# (read-only) so those can be hidden.
$script:DiscoverScript = {
    param($sqlServer)
    function ConvertTo-IpString([long]$n) {
        '{0}.{1}.{2}.{3}' -f (($n -shr 24) -band 255), (($n -shr 16) -band 255), (($n -shr 8) -band 255), ($n -band 255)
    }
    function Read-FirstColumn([string]$ConnStr, [string]$Sql) {
        $list = @()
        $c = New-Object System.Data.SqlClient.SqlConnection $ConnStr
        try {
            $c.Open()
            $cmd = $c.CreateCommand()
            $cmd.CommandText    = $Sql
            $cmd.CommandTimeout = 10
            $rd = $cmd.ExecuteReader()
            while ($rd.Read()) {
                if (-not $rd.IsDBNull(0)) {
                    $v = ([string]$rd.GetValue(0)).Trim()
                    if ($v) { $list += $v }
                }
            }
            $rd.Close()
        } finally { $c.Dispose() }
        return $list
    }
    # 1) which networks is this server on?
    $own  = @{}
    $nets = @{}
    foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
        if ($nic.OperationalStatus -ne 'Up') { continue }
        if ($nic.NetworkInterfaceType -eq 'Loopback' -or $nic.NetworkInterfaceType -eq 'Tunnel') { continue }
        foreach ($ua in $nic.GetIPProperties().UnicastAddresses) {
            if ($ua.Address.AddressFamily -ne 'InterNetwork') { continue }
            $ipText = $ua.Address.ToString()
            if ($ipText.StartsWith('169.254.') -or $ipText.StartsWith('127.')) { continue }
            $own[$ipText] = $true
            $b = $ua.Address.GetAddressBytes()
            $ipInt  = ([long]$b[0] -shl 24) -bor ([long]$b[1] -shl 16) -bor ([long]$b[2] -shl 8) -bor [long]$b[3]
            $prefix = [int]$ua.PrefixLength
            if ($prefix -lt 24) { $prefix = 24 }        # never sweep more than 254 addresses per network
            if ($prefix -gt 30) { continue }
            $size = [long]1 -shl (32 - $prefix)
            $net  = $ipInt - ($ipInt % $size)
            $nets["$net/$prefix"] = @{ Net = $net; Size = $size; Prefix = $prefix }
        }
    }
    $targets  = @()
    $netNames = @()
    foreach ($n in $nets.Values) {
        $netNames += ('{0}/{1}' -f (ConvertTo-IpString $n.Net), $n.Prefix)
        for ($i = 1; $i -lt ($n.Size - 1); $i++) {
            $addr = ConvertTo-IpString ($n.Net + $i)
            if (-not $own.ContainsKey($addr)) { $targets += $addr }
        }
    }
    if ($targets.Count -gt 1020) { $targets = $targets[0..1019] }
    # 2) ping + RDP port on every address, all at once
    $probes = @()
    foreach ($ip in $targets) {
        $p = @{ Ip = $ip; Ping = $null; Tcp = $null; Client = $null }
        try { $p.Ping = (New-Object System.Net.NetworkInformation.Ping).SendPingAsync($ip, 1500) } catch {}
        try { $p.Client = New-Object System.Net.Sockets.TcpClient; $p.Tcp = $p.Client.ConnectAsync($ip, 3389) } catch {}
        $probes += $p
    }
    $tasks = New-Object 'System.Collections.Generic.List[System.Threading.Tasks.Task]'
    foreach ($p in $probes) {
        if ($p.Ping) { $tasks.Add($p.Ping) }
        if ($p.Tcp)  { $tasks.Add($p.Tcp) }
    }
    if ($tasks.Count -gt 0) {
        try { [void][System.Threading.Tasks.Task]::WaitAll($tasks.ToArray(), 4000) } catch {}
    }
    $hostsOut = @()
    foreach ($p in $probes) {
        $pingOk  = $false
        $rdpOpen = $false
        if ($p.Ping -and $p.Ping.Status -eq 'RanToCompletion') { $pingOk = ($p.Ping.Result.Status -eq 'Success') }
        if ($p.Tcp  -and $p.Tcp.Status  -eq 'RanToCompletion') { $rdpOpen = [bool]$p.Client.Connected }
        if ($p.Client) { try { $p.Client.Close() } catch {} }
        if ($pingOk -or $rdpOpen) { $hostsOut += @{ Ip = $p.Ip; Rdp = $rdpOpen; Name = '' } }
    }
    # 3) names of the ones that answered
    $dnsTasks = @{}
    foreach ($h in $hostsOut) {
        try { $dnsTasks[$h.Ip] = [System.Net.Dns]::GetHostEntryAsync($h.Ip) } catch {}
    }
    if ($dnsTasks.Count -gt 0) {
        try { [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($dnsTasks.Values), 4000) } catch {}
    }
    foreach ($h in $hostsOut) {
        $tk = $dnsTasks[$h.Ip]
        if ($tk -and $tk.Status -eq 'RanToCompletion') {
            $hn = [string]$tk.Result.HostName
            if ($hn -and $hn -ne $h.Ip) { $h.Name = $hn }
        }
    }
    # 4) GURU reader and cash-device IPs (read-only), so they can be hidden
    $readerSet = @{}
    $sqlNote   = ''
    try {
        $base    = "Server=$sqlServer;Integrated Security=SSPI;TrustServerCertificate=True;Connect Timeout=5"
        $dbNames = @(Read-FirstColumn $base 'SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0')
        foreach ($db in $dbNames) {
            foreach ($sql in @('SELECT IPAddress FROM dbo.Reader_Units', 'SELECT IP_Address FROM dbo.Cash_Infinity_Settings')) {
                try {
                    foreach ($v in @(Read-FirstColumn "$base;Initial Catalog=$db" $sql)) { $readerSet[$v] = $true }
                } catch {}
            }
        }
    } catch { $sqlNote = $_.Exception.Message }
    $final = @()
    foreach ($h in $hostsOut) {
        $final += [PSCustomObject]@{ Ip = $h.Ip; Name = $h.Name; Rdp = $h.Rdp; Reader = $readerSet.ContainsKey($h.Ip) }
    }
    [PSCustomObject]@{ Networks = ($netNames -join ', '); Hosts = $final; ReaderCount = $readerSet.Count; SqlNote = $sqlNote }
}
# Keys used to recognise a host: its name (full and short form), or its IP when it has no name
function Get-HostKeys([string]$Name, [string]$Ip) {
    $keys = @()
    if ($Name) {
        $n = $Name.ToLower()
        $keys += $n
        if ($n.Contains('.')) { $keys += $n.Split('.')[0] }
    } else {
        $keys += $Ip
    }
    return $keys
}
function Get-KnownDeviceKeys {
    $k = @{}
    foreach ($d in $script:Devices) {
        foreach ($x in @(Get-HostKeys ([string]$d.Name) '')) { $k[$x] = $true }
        foreach ($ip in @($d.CurrentIP, $d.LastKnownIP)) { if ($ip) { $k[[string]$ip] = $true } }
    }
    return $k
}
function Get-DiscoverCandidates([bool]$RdpOnly, [bool]$HideReaders, [string]$Query) {
    $known = Get-KnownDeviceKeys
    $out = @()
    foreach ($h in @($script:DiscResults)) {
        if (-not $h) { continue }
        if ($HideReaders -and $h.Reader) { continue }
        if ($RdpOnly -and -not $h.RdpOk) { continue }
        $hidden = $false
        foreach ($k in @(Get-HostKeys $h.HostName $h.Ip)) {
            if ($script:IgnoredHosts.ContainsKey($k) -or $known.ContainsKey($k)) { $hidden = $true }
        }
        if ($hidden) { continue }
        if ($Query -and ($h.Name.IndexOf($Query, [StringComparison]::OrdinalIgnoreCase) -lt 0) -and ($h.Ip.IndexOf($Query, [StringComparison]::OrdinalIgnoreCase) -lt 0)) { continue }
        $out += $h
    }
    return $out
}
function Update-DiscoverList {
    $script:DiscList.Clear()
    foreach ($h in @(Get-DiscoverCandidates ([bool]$chkDscRdp.IsChecked) ([bool]$chkDscReaders.IsChecked) ($txtDscSearch.Text.Trim()))) {
        $script:DiscList.Add($h)
    }
    $txtDscCount.Text = "$($script:DiscList.Count) shown of $(@($script:DiscResults).Count) found"
}
# Adds the given discovered hosts to the Devices list (hostname + the IP they answered on). Returns "NAME (IP)" for each one added.
function Add-DiscoveredDevices($items) {
    $now   = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    $added = @()
    foreach ($h in @($items)) {
        $nm = [string]$h.HostName
        if (-not $nm -or $nm -notmatch '^[A-Za-z0-9._-]+$') { $nm = [string]$h.Ip }
        if (@($script:Devices | Where-Object { $_.Name -eq $nm }).Count -gt 0) { continue }
        $script:Devices.Add((New-DeviceObject $nm ([string]$h.Ip) $now))    # the IP is stored right away
        $added += "$nm ($($h.Ip))"
    }
    if ($added.Count -gt 0) {
        Save-AllConfig
        [void](Start-DeviceScan)
    }
    return $added
}
function Start-DiscoverScan {
    if ($script:DiscoverScan) { return }
    $btnDscScan.IsEnabled = $false
    $txtDscStatus.Text = 'Scanning... this takes about 10-20 seconds.'
    try {
        $rs = [runspacefactory]::CreateRunspace()
        $rs.Open()
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddScript($script:DiscoverScript.ToString()).AddArgument($script:GuruSqlServer)
        $script:DiscoverScan = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
    } catch {
        $script:DiscoverScan = $null
        $btnDscScan.IsEnabled = $true
        $txtDscStatus.Text = "Could not start the scan: $($_.Exception.Message)"
    }
}
function Complete-DiscoverScan {
    $scan = $script:DiscoverScan
    $script:DiscoverScan = $null
    $btnDscScan.IsEnabled = $true
    $res = $null
    try { $res = @($scan.PS.EndInvoke($scan.Handle)) | Select-Object -First 1 }
    catch { $txtDscStatus.Text = "Scan failed: $($_.Exception.Message)"; return }
    finally { try { $scan.PS.Dispose(); $scan.RS.Close(); $scan.RS.Dispose() } catch {} }
    if (-not $res) { $txtDscStatus.Text = 'The scan returned nothing.'; return }
    $found = @()
    foreach ($h in @($res.Hosts)) {
        if (-not $h) { continue }
        $name = [string]$h.Name
        $notes = @()
        if ($h.Reader)       { $notes += 'GURU reader / cash device' }
        elseif (-not $h.Rdp) { $notes += 'Remote Desktop closed' }
        if (-not $name)      { $notes += 'no name found' }
        $shown = '(no name)'; if ($name) { $shown = $name }
        $rdpText = 'Closed';  if ($h.Rdp) { $rdpText = 'Open' }
        $found += [PSCustomObject]@{
            Selected = $false; Name = $shown; HostName = $name; Ip = [string]$h.Ip
            Rdp = $rdpText; RdpOk = [bool]$h.Rdp; Reader = [bool]$h.Reader; Note = ($notes -join '; ')
        }
    }
    $script:DiscResults = @($found | Sort-Object { [version]$_.Ip })
    $msg = "Scanned $($res.Networks). Found $($script:DiscResults.Count) responding."
    if ($res.SqlNote) { $msg += " GURU reader list unavailable ($($res.SqlNote))." }
    else              { $msg += " $($res.ReaderCount) known GURU reader/cash IPs checked." }
    $txtDscStatus.Text = $msg
    Update-DiscoverList
    if ($script:AutoAddDiscovered) {
        $new = @(Get-DiscoverCandidates $true $true '')          # PCs with Remote Desktop open, not readers, not ignored, not already listed
        if ($new.Count -gt 0) {
            $names = @(Add-DiscoveredDevices $new)
            Update-DiscoverList
            $shownNames = ($names | Select-Object -First 4) -join ', '
            if ($names.Count -gt 4) { $shownNames += ", +$($names.Count - 4) more" }
            $txtDscStatus.Text = "$msg Added $($names.Count): $shownNames"
        }
    }
}
$btnDevDiscover.Add_Click({ $pnlRemote.Visibility = 'Collapsed'; $pnlStationSnap.Visibility = 'Collapsed'; $pnlDiscover.Visibility = 'Visible'; Update-DiscoverList })
$btnDscClose.Add_Click({ $pnlDiscover.Visibility = 'Collapsed' })
$btnDscScan.Add_Click({ Start-DiscoverScan })
$chkDscRdp.Add_Click({ Update-DiscoverList })
$chkDscReaders.Add_Click({ Update-DiscoverList })
$txtDscSearch.Add_TextChanged({ Update-DiscoverList })
$btnDscAdd.Add_Click({
    $sel = @($script:DiscList | Where-Object { $_.Selected })
    if ($sel.Count -eq 0) { $txtDscStatus.Text = 'Tick at least one device first.'; return }
    $names = @(Add-DiscoveredDevices $sel)
    Update-DiscoverList
    $txtDscStatus.Text = "Added $($names.Count) device(s) to the Devices list."
})
$btnDscIgnore.Add_Click({
    $sel = @($script:DiscList | Where-Object { $_.Selected })
    if ($sel.Count -eq 0) { $txtDscStatus.Text = 'Tick at least one device first.'; return }
    foreach ($h in $sel) {
        foreach ($k in @(Get-HostKeys ([string]$h.HostName) ([string]$h.Ip))) { $script:IgnoredHosts[$k] = $true }
    }
    Save-AllConfig
    Update-DiscoverList
    $txtDscStatus.Text = "Ignoring $($sel.Count) device(s) from now on."
})
# ------------------------------------------------------------
# UPDATE SERVICE ROWS
# ------------------------------------------------------------
function Update-ServiceResourceMetricDisplay {
    param($Row, $Metrics)
    if (-not $Metrics) {
        $Row.MetricsTb.Text = 'CPU --  MEM --  Disk R/W --'
        $Row.MetricsTb.ToolTip = 'Process metrics are not available yet.'
        return
    }
    $cpuText = if ($null -eq $Metrics.CpuPercent) { '--' } else { '{0:N1}%' -f $Metrics.CpuPercent }
    $memoryText = if ($null -eq $Metrics.MemoryMB) { '--' } else { '{0:N1} MB' -f $Metrics.MemoryMB }
    $readText = if ($null -eq $Metrics.ReadMBps) { '--' } else { '{0:N2}' -f $Metrics.ReadMBps }
    $writeText = if ($null -eq $Metrics.WriteMBps) { '--' } else { '{0:N2}' -f $Metrics.WriteMBps }
    $Row.MetricsTb.Text = "CPU $cpuText  MEM $memoryText  Disk R/W $readText/$writeText MB/s"
    $tooltip = 'Process-level metrics: CPU is a share of total system capacity, memory is working set, and disk is read/write I/O rate. Services sharing a process show the same values.'
    if ($Metrics.Note) { $tooltip += "`r`n$($Metrics.Note)" }
    if ($Metrics.ProcessId -gt 0) { $tooltip += "`r`nProcess ID: $($Metrics.ProcessId)" }
    $Row.MetricsTb.ToolTip = $tooltip
}
$script:ServiceRecoveryWorker = {
    param([string]$name)
    $ErrorActionPreference = 'Stop'
    $service = Get-Service -Name $name -ErrorAction Stop
    if ($service.Status -eq 'Running') { return 'Already running' }
    if ($service.Status -ne 'Stopped') { throw "Service is $($service.Status); automatic start was not attempted." }
    if ($service.StartType.ToString() -eq 'Disabled') { throw 'Service startup type is Disabled.' }
    $service.Start()
    $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Running, [TimeSpan]::FromSeconds(30))
    $service.Refresh()
    if ($service.Status -ne 'Running') { throw "Service did not reach Running (status: $($service.Status))." }
    return 'Started'
}
function Start-ServiceRecovery($Def, $State, [datetime]$Now) {
    $name = [string]$Def.Name
    $State.Attempts++
    $State.NextAttempt = $Now.AddSeconds(60)
    $attempt = $State.Attempts
    $rs = $null; $ps = $null
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ServiceRecoveryWorker.ToString()).AddArgument($name)
        $script:ServiceRecoveryJobs[$name] = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Def = $Def; Attempt = $attempt }
    } catch {
        if ($ps) { $ps.Dispose() }
        if ($rs) { $rs.Dispose() }
        Add-HistoryEntry -ServiceName $Def.Display -Group $Def.Group -OldStatus 'Stopped' -NewStatus 'Auto start failed' -Note "Attempt $attempt of 3 could not start: $($_.Exception.Message)"
        return
    }
    Add-HistoryEntry -ServiceName $Def.Display -Group $Def.Group -OldStatus 'Stopped' -NewStatus 'Auto start' -Note "Attempt $attempt of 3 started."
}
function Complete-ServiceRecovery([string]$Name) {
    $job = $script:ServiceRecoveryJobs[$Name]
    $script:ServiceRecoveryJobs.Remove($Name)
    try {
        $result = @($job.PS.EndInvoke($job.Handle))
        if ($job.PS.HadErrors) { throw $job.PS.Streams.Error[0] }
        if ($result.Count -ne 1) { throw 'Automatic start returned no result.' }
        Add-HistoryEntry -ServiceName $job.Def.Display -Group $job.Def.Group -OldStatus 'Stopped' -NewStatus 'Auto start complete' -Note "Attempt $($job.Attempt) of 3: $($result[0])."
    } catch {
        $errorDetail = $_.Exception
        while ($errorDetail.InnerException) { $errorDetail = $errorDetail.InnerException }
        Add-HistoryEntry -ServiceName $job.Def.Display -Group $job.Def.Group -OldStatus 'Stopped' -NewStatus 'Auto start failed' -Note "Attempt $($job.Attempt) of 3: $($errorDetail.Message)"
    } finally { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() }
}
function Update-ServiceRecovery($Def, [string]$Old, [string]$Status, [datetime]$Now) {
    $name = [string]$Def.Name
    if ($Def['MonitorOnly'] -or (Test-Skipped $name)) {
        $script:ServiceRecovery.Remove($name)
        return
    }
    if ($Status -eq 'Running' -and $script:RecoverySuppressed.ContainsKey($name)) {
        $script:RecoverySuppressed.Remove($name)
    }
    if ($script:RecoverySuppressed.ContainsKey($name)) {
        $script:ServiceRecovery.Remove($name)
        return
    }
    if ($Old -eq 'Running' -and $Status -in @('Stopped', 'StopPending', 'Error') -and -not $script:ServiceRecovery.ContainsKey($name)) {
        $script:ServiceRecovery[$name] = [PSCustomObject]@{ Attempts = 0; NextAttempt = $Now; RunningSince = $null; Exhausted = $false }
    }
    if (-not $script:ServiceRecovery.ContainsKey($name)) { return }
    $state = $script:ServiceRecovery[$name]
    if ($Status -eq 'Running') {
        if ($null -eq $state.RunningSince) { $state.RunningSince = $Now }
        if (($Now - $state.RunningSince).TotalSeconds -ge 60 -and -not $script:ServiceRecoveryJobs.ContainsKey($name)) {
            $script:ServiceRecovery.Remove($name)
        }
        return
    }
    $state.RunningSince = $null
    if ($Status -ne 'Stopped' -or $script:ServiceRecoveryJobs.ContainsKey($name)) { return }
    if ($state.Attempts -ge 3) {
        if (-not $state.Exhausted) {
            $state.Exhausted = $true
            Add-HistoryEntry -ServiceName $Def.Display -Group $Def.Group -OldStatus 'Stopped' -NewStatus 'Auto recovery exhausted' -Note 'Three attempts used; manual intervention is required.'
        }
        return
    }
    if ($Now -ge $state.NextAttempt) { Start-ServiceRecovery $Def $state $Now }
}
function Update-ServiceRow {
    param([string]$Name)
    $row = $script:ServiceRows[$Name]
    if (-not $row) { return }
    $def = $row.Def
    $st  = $script:ServiceCache[$def.Name]
    if (-not $st) {
        $st = Get-SafeServiceStatus $def.Name
        $script:ServiceCache[$def.Name] = $st
    }
    Update-ServiceResourceMetricDisplay $row $script:ServiceResourceMetrics[$def.Name]
    $wasAuto = $script:AutoOff.ContainsKey($def.Name)
    # Not installed on this machine: switch the toggle off automatically and say why
    if ($st.Status -eq 'NotFound') {
        $script:AutoOff[$def.Name] = 'Service not found'
        if (-not $wasAuto) {
            Add-HistoryEntry -ServiceName $def.Display -Group $def.Group -OldStatus '' -NewStatus 'Auto Off' -Note 'Service not found - monitoring switched off automatically'
        }
        $row.Toggle.IsChecked = $false
        $row.Toggle.IsEnabled = $false
        $row.Toggle.ToolTip   = 'Service not found on this machine. Re-checked on every refresh.'
        $row.StatusTb.Text    = 'Service not found'
        $row.NoteTb.Text      = "{0}  |  Not installed on this machine - switched off automatically" -f $def.Name
        $row.Dot.Fill         = ColorBrush '#6C7086'
        $row.Card.Opacity     = 0.5
        $row.Restart.IsEnabled = $false
        $script:PreviousStates.Remove($def.Name)
        $script:ServiceRecovery.Remove($def.Name)
        return
    }
    $row.Restart.IsEnabled = $script:IsAdmin
    # Service reappeared: give the toggle back (respecting any manual off)
    if ($wasAuto) {
        $script:AutoOff.Remove($def.Name)
        $row.Toggle.IsEnabled = $true
        $row.Toggle.IsChecked = -not $script:DisabledServices.ContainsKey($def.Name)
        $row.Toggle.ToolTip   = if ($def['MonitorOnly']) { 'On = monitored only; automatic recovery is disabled' } else { 'On = monitored, included in Start/Stop/Restart All, and automatically recovered after an unexpected stop' }
        Add-HistoryEntry -ServiceName $def.Display -Group $def.Group -OldStatus 'Auto Off' -NewStatus 'Auto On' -Note 'Service found - monitoring resumed'
    }
    $row.NoteTb.Text = "{0}  |  Startup: {1}" -f $def.Name, $st.StartType
    #Added by Mike
    if ($st.StartType -eq 'Disabled') {
        $row.StatusTb.Text = 'Disabled'
        $row.Dot.Fill      = ColorBrush '#6C7086'
        $row.Card.Opacity  = 0.5
        $script:PreviousStates.Remove($def.Name)
        $script:ServiceRecovery.Remove($def.Name)
        return
    }
    # Switched off by the user
    if ($script:DisabledServices.ContainsKey($def.Name)) {
        $row.StatusTb.Text = 'Monitoring off'
        $row.Dot.Fill      = ColorBrush '#6C7086'
        $row.Card.Opacity  = 0.5
        $script:PreviousStates.Remove($def.Name)
        $script:ServiceRecovery.Remove($def.Name)
        return
    }
    $row.Card.Opacity = 1.0
    $old = $script:PreviousStates[$def.Name]
    $script:PreviousStates[$def.Name] = $st.Status
    $row.StatusTb.Text = $st.Status
    $row.Dot.Fill      = Get-StatusBrush $st.Status
    if ($old -and $old -ne $st.Status) {
        Add-HistoryEntry -ServiceName $def.Display -Group $def.Group -OldStatus $old -NewStatus $st.Status -Note ''
        # Running -> offline counts toward the email alert (unless we stopped it from the dashboard)
        if ($old -eq 'Running' -and ($st.Status -in @('Stopped', 'StopPending', 'Disabled', 'Error'))) {
            if ($script:ExpectedStops.ContainsKey($def.Name)) { $script:ExpectedStops.Remove($def.Name) }
            else { Register-OfflineEvent $def $st.Status }
        }
    }
    Update-ServiceRecovery $def $old $st.Status ([datetime]::Now)
}
function Update-AllServices {
    $script:ServiceCache = @{}
    $script:ServiceResourceMetrics = Get-ServiceResourceMetrics
    foreach ($def in $script:ServiceDefs) {
        $script:ServiceCache[$def.Name] = Get-SafeServiceStatus $def.Name
        Update-ServiceRow $def.Name
    }
    Refresh-Summary
    $script:NextServiceRefresh = [datetime]::Now.AddSeconds(3)
}
# ------------------------------------------------------------
# FILTERING
# ------------------------------------------------------------
function Apply-Filter {
    param([string]$group)
    $script:ActiveFilter = $group
    foreach ($def in $script:ServiceDefs) {
        $row = $script:ServiceRows[$def.Name]
        if (-not $row) { continue }
        if ($group -eq 'All' -or $def.Group -eq $group) {
            $row.Card.Visibility = [System.Windows.Visibility]::Visible
        } else {
            $row.Card.Visibility = [System.Windows.Visibility]::Collapsed
        }
    }
}
# ------------------------------------------------------------
# CONFIG + SLIDER INITIALIZATION
# ------------------------------------------------------------
function Initialize-UnifiConfig($config) {
    $unifiProperty = $config.PSObject.Properties['Unifi']
    if ($unifiProperty -and $unifiProperty.Value) {
        foreach ($name in @('ApiKeyEnc', 'CertificateOrigin', 'CertificateSha256')) {
            $saved = $unifiProperty.Value.PSObject.Properties[$name]
            if ($saved -and $null -ne $saved.Value) { $script:UnifiConfig[$name] = [string]$saved.Value }
        }
    }
}
$config = Load-Config
Initialize-UnifiConfig $config
$dp = $config.PSObject.Properties['DisabledServices']
if ($dp -and $dp.Value) {
    foreach ($n in @($dp.Value)) { $script:DisabledServices[[string]$n] = $true }
}
$sp = $config.PSObject.Properties['Smtp']
if ($sp -and $sp.Value) {
    foreach ($k in @($script:SmtpConfig.Keys)) {
        $p = $sp.Value.PSObject.Properties[$k]
        if ($p -and $null -ne $p.Value) { $script:SmtpConfig[$k] = $p.Value }
    }
}
$dv = $config.PSObject.Properties['Devices']
if ($dv -and $dv.Value) {
    foreach ($d in @($dv.Value)) {
        $dn = [string]$d.Name
        if ($dn -notmatch '^[A-Za-z0-9._-]+$') { continue }
        $li = ''; $ls = ''
        if ($d.PSObject.Properties['LastKnownIP'] -and $d.LastKnownIP) { $li = [string]$d.LastKnownIP }
        if ($d.PSObject.Properties['LastSeen'] -and $d.LastSeen)       { $ls = [string]$d.LastSeen }
        $script:Devices.Add((New-DeviceObject $dn $li $ls))
    }
}
$up = $config.PSObject.Properties['Update']
if ($up -and $up.Value) {
    foreach ($k in @($script:UpdateConfig.Keys)) {
        $p = $up.Value.PSObject.Properties[$k]
        if ($p -and $null -ne $p.Value) { $script:UpdateConfig[$k] = $p.Value }
    }
}
$aa = $config.PSObject.Properties['AutoAddDiscovered']
if ($aa -and $null -ne $aa.Value) { $script:AutoAddDiscovered = [bool]$aa.Value }
$ig = $config.PSObject.Properties['IgnoredHosts']
if ($ig -and $ig.Value) {
    foreach ($x in @($ig.Value)) { $script:IgnoredHosts[[string]$x] = $true }
}
$sq = $config.PSObject.Properties['SqlServer']
if ($sq -and $sq.Value) { $script:GuruSqlServer = [string]$sq.Value }
$lm = $config.PSObject.Properties['SqlMaintenance']
if ($lm -and $lm.Value) {
    $logNameSetting = $lm.Value.PSObject.Properties['LogicalLogName']
    if ($logNameSetting) {
        $logNameValue = ([string]$logNameSetting.Value).Trim()
        if ($logNameValue.Length -ge 1 -and $logNameValue.Length -le 128 -and $logNameValue -notmatch '[\x00-\x1F]') {
            $script:SqlMaintenanceConfig['LogicalLogName'] = $logNameValue
        }
    }
    $targetSetting = $lm.Value.PSObject.Properties['ShrinkTargetMB']
    if ($targetSetting) {
        $targetValue = 0
        if ([int]::TryParse([string]$targetSetting.Value, [ref]$targetValue) -and $targetValue -ge 1 -and $targetValue -le 10240) {
            $script:SqlMaintenanceConfig['ShrinkTargetMB'] = $targetValue
        }
    }
    $growthSetting = $lm.Value.PSObject.Properties['GrowthMB']
    if ($growthSetting) {
        $growthValue = 0
        if ([int]::TryParse([string]$growthSetting.Value, [ref]$growthValue) -and $growthValue -ge 1 -and $growthValue -le 10240) {
            $script:SqlMaintenanceConfig['GrowthMB'] = $growthValue
        }
    }
    $directorySetting = $lm.Value.PSObject.Properties['BackupDirectory']
    if ($directorySetting) {
        $directoryValue = ([string]$directorySetting.Value).Trim()
        if ($directoryValue -match '^(?:[A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)') {
            $script:SqlMaintenanceConfig['BackupDirectory'] = $directoryValue.TrimEnd('\')
        }
    }
}
$sn = $config.PSObject.Properties['Snapshot']
if ($sn -and $sn.Value) {
    foreach ($k in @($script:SnapshotConfig.Keys)) {
        $p = $sn.Value.PSObject.Properties[$k]
        if ($p -and $null -ne $p.Value) { $script:SnapshotConfig[$k] = [int]$p.Value }
    }
}
$sh = $config.PSObject.Properties['Shrink']
if ($sh -and $sh.Value) {
    foreach ($k in @($script:ShrinkConfig.Keys)) {
        $p = $sh.Value.PSObject.Properties[$k]
        if ($p -and $null -ne $p.Value) { $v = 0; if ([int]::TryParse([string]$p.Value, [ref]$v)) { $script:ShrinkConfig[$k] = $v } }
    }
    # v2.23 renamed GuardMin to FullBackupMin (same number, opposite meaning) - honour a file saved by the old build
    $oldGuard = $sh.Value.PSObject.Properties['GuardMin']
    if ($oldGuard -and -not $sh.Value.PSObject.Properties['FullBackupMin'] -and $null -ne $oldGuard.Value) {
        $v = 0; if ([int]::TryParse([string]$oldGuard.Value, [ref]$v)) { $script:ShrinkConfig['FullBackupMin'] = $v }
    }
}
$ss = $config.PSObject.Properties['StationType']
if ($ss -and $ss.Value) { $script:SsConfig['TypeOverride'] = [string]$ss.Value }
function New-PackageObject([string]$Name, [string]$Installer, [bool]$WholeFolder, [string]$InstArgs) {
    $copy = 'Installer only'; if ($WholeFolder) { $copy = 'Whole folder' }
    [PSCustomObject]@{ Name = $Name; Installer = $Installer; WholeFolder = $WholeFolder; Copy = $copy; Args = $InstArgs; Result = '' }
}
$swp = $config.PSObject.Properties['Software']
if ($swp -and $swp.Value) {
    $r = $swp.Value.PSObject.Properties['StationRoot']
    if ($r -and $r.Value -and ([string]$r.Value -match '^[A-Za-z]:\\')) { $script:SoftwareConfig['StationRoot'] = [string]$r.Value }
    $pk = $swp.Value.PSObject.Properties['Packages']
    if ($pk -and $pk.Value) {
        foreach ($x in @($pk.Value)) {
            if (-not $x -or -not $x.Name -or -not $x.Installer) { continue }
            $a = ''; if ($x.PSObject.Properties['Args'] -and $x.Args) { $a = [string]$x.Args }
            $w = $true; if ($x.PSObject.Properties['WholeFolder']) { $w = [bool]$x.WholeFolder }
            $script:Packages.Add((New-PackageObject ([string]$x.Name) ([string]$x.Installer) $w $a))
        }
    }
}
function New-ApObject([string]$Ip, [string]$Name, [string]$LastSeen) {
    $parts = $Ip.Split('.')
    $key = ''; if ($parts.Count -eq 4) { $key = '{0:D3}{1:D3}{2:D3}{3:D3}' -f [int]$parts[0], [int]$parts[1], [int]$parts[2], [int]$parts[3] }
    [PSCustomObject]@{ Status = 'Not checked'; Ip = $Ip; Name = $Name; Ms = ''; LastSeen = $LastSeen; Since = ''; SortKey = $key }
}
$apc = $config.PSObject.Properties['AccessPoints']
if ($apc -and $apc.Value) {
    $av = $apc.Value
    foreach ($k in 'RangeStart', 'RangeEnd', 'UnifiUrl') {
        $p = $av.PSObject.Properties[$k]
        if ($p -and $null -ne $p.Value) { $script:ApConfig[$k] = [string]$p.Value }
    }
    # v2.20: the old default (UniFi cloud sign-in page) moves to the local UniFi app
    if (([string]$script:ApConfig['UnifiUrl']).TrimEnd('/') -eq 'https://unifi.ui.com') { $script:ApConfig['UnifiUrl'] = 'https://localhost:8443' }
    $p = $av.PSObject.Properties['PingSecs']
    if ($p -and $p.Value) { $v = [int]$p.Value; if ($v -ge 15 -and $v -le 3600) { $script:ApConfig['PingSecs'] = $v } }
    $p = $av.PSObject.Properties['Known']
    if ($p -and $p.Value) {
        foreach ($x in @($p.Value)) {
            $ip = [string]$x.Ip
            if ($ip -notmatch '^\d{1,3}(\.\d{1,3}){3}$') { continue }
            $nm = ''; if ($x.PSObject.Properties['Name'] -and $x.Name) { $nm = [string]$x.Name }
            $ls = ''; if ($x.PSObject.Properties['LastSeen'] -and $x.LastSeen) { $ls = [string]$x.LastSeen }
            $script:ApList.Add((New-ApObject $ip $nm $ls))
        }
    }
}
$script:ApCountdown = [int]$script:ApConfig['PingSecs']
$ds = $config.PSObject.Properties['DeviceSeconds']
if ($ds -and $ds.Value) { $v = [int]$ds.Value; if ($v -ge 30 -and $v -le 3600) { $script:DeviceSecs = $v } }
$script:DeviceCountdown = $script:DeviceSecs
# ------------------------------------------------------------
# ADMIN BADGES
# ------------------------------------------------------------
if ($script:IsAdmin) {
    $adminBadge.Visibility    = [System.Windows.Visibility]::Collapsed   # always admin (script self-elevates); space used by the DB badge
    $nonAdminBadge.Visibility = [System.Windows.Visibility]::Collapsed
} else {
    $adminBadge.Visibility    = [System.Windows.Visibility]::Collapsed
    $nonAdminBadge.Visibility = [System.Windows.Visibility]::Visible
}
$btnStartAll.IsEnabled   = $script:IsAdmin
$btnStopAll.IsEnabled    = $script:IsAdmin
$btnRestartAll.IsEnabled = $script:IsAdmin
# ------------------------------------------------------------
# SYSTEM TRAY SETUP
# ------------------------------------------------------------
$script:TrayIcon = New-Object System.Windows.Forms.NotifyIcon
$script:TrayIcon.Icon    = [System.Drawing.SystemIcons]::Application
$script:TrayIcon.Visible = $true
$script:TrayIcon.Text    = "EMBED Services Dashboard"
$ctxMenu   = New-Object System.Windows.Forms.ContextMenuStrip
$miShow    = $ctxMenu.Items.Add('Show Dashboard')
$ctxMenu.Items.Add('-') | Out-Null
$miRefresh = $ctxMenu.Items.Add('Refresh Now')
$ctxMenu.Items.Add('-') | Out-Null
$miExit    = $ctxMenu.Items.Add('Exit')
$miShow.Add_Click({
    $window.Show()
    $window.WindowState = [Windows.WindowState]::Normal
    $window.Activate()
})
$miRefresh.Add_Click({
    Set-StatusColor 'Updating'
    Set-TrayIconColor 'Updating'
    $statusBar.Text = "Tray refresh..."
    Update-AllServices
})
$miExit.Add_Click({
    $script:TrayIcon.Visible = $false
    $script:TrayIcon.Dispose()
    if ($script:TrayHIcon -ne [IntPtr]::Zero) { [void][Win32.NativeIcon]::DestroyIcon($script:TrayHIcon) }
    $script:Timer.Stop()
    [System.Windows.Application]::Current.Shutdown()
})
$script:TrayIcon.ContextMenuStrip = $ctxMenu
$script:TrayIcon.Add_DoubleClick({
    $window.Show()
    $window.WindowState = 'Normal'
    $window.Activate()
})
$window.Add_Closing({
    $_.Cancel = $true
    $window.Hide()
})
# ------------------------------------------------------------
# BUTTON WIRES
# ------------------------------------------------------------
$btnRefresh.Add_Click({
    Set-StatusColor 'Updating'
    Set-TrayIconColor 'Updating'
    $statusBar.Text = "Manual refresh..."
    Update-AllServices
    Start-DbVersionCheck
    Start-SqlCheck
    if ($script:LastReaderLoad -ne [datetime]::MinValue) { Start-ReaderLoad }
})
$btnClearHistory.Add_Click({
    $answer = [System.Windows.MessageBox]::Show(
        'Clear the history shown here and delete the saved history files?',
        'Clear History', 'YesNo', 'Warning')
    if ($answer -ne 'Yes') { return }
    try {
        if (Test-Path -LiteralPath $script:HistoryDir) {
            Get-ChildItem -LiteralPath $script:HistoryDir -Filter 'History_*.csv' -File -ErrorAction Stop |
                Remove-Item -Force -ErrorAction Stop
        }
    } catch {
        $statusBar.Text = "Could not clear saved history: $($_.Exception.Message)"
        return
    }
    $script:HistoryList.Clear()
    $statEvents.Text = '0'
    $statusBar.Text = 'History cleared.'
})
$btnFilterAll.Add_Click({ Apply-Filter 'All' })
$btnFilterApi.Add_Click({ Apply-Filter 'API' })
$btnFilterCore.Add_Click({ Apply-Filter 'Core' })
$btnFilterSQL.Add_Click({ Apply-Filter 'SQL' })
$btnFilterRemote.Add_Click({ Apply-Filter 'Remote' })
# EMBED services in start order (skipped / monitor-only services left out)
function Get-ControllableDefs([switch]$Reverse) {
    $defs   = @($script:ServiceDefs | Where-Object { -not (Test-Skipped $_.Name) -and -not $_['MonitorOnly'] })
    $sorted = @($defs | Sort-Object { $i = [array]::IndexOf($script:StartOrder, $_.Name); if ($i -lt 0) { 999 } else { $i } })
    if ($Reverse) { [array]::Reverse($sorted) }
    return $sorted
}
function Invoke-BulkAction([string]$Action) {
    if (-not $script:IsAdmin) { return }
    if ($script:ServiceRecoveryJobs.Count -gt 0) {
        $statusBar.Text = 'Automatic service recovery is still running; try the bulk action again when it finishes.'
        return
    }
    $statusBar.Text = "$Action All in progress..."
    $window.Dispatcher.Invoke([Action]{}, [System.Windows.Threading.DispatcherPriority]::Render)
    if ($Action -eq 'Stop' -or $Action -eq 'Restart') {
        foreach ($d in @(Get-ControllableDefs -Reverse)) {
            Add-HistoryEntry -ServiceName $d.Display -Group $d.Group -OldStatus '' -NewStatus "$Action All: stop" -Note (Stop-ServiceSafe $d.Name)
        }
    }
    if ($Action -eq 'Start' -or $Action -eq 'Restart') {
        foreach ($d in @(Get-ControllableDefs)) {
            Add-HistoryEntry -ServiceName $d.Display -Group $d.Group -OldStatus '' -NewStatus "$Action All: start" -Note (Start-ServiceSafe $d.Name)
        }
    }
    Update-AllServices
}
$btnStartAll.Add_Click({   Invoke-BulkAction 'Start' })
$btnStopAll.Add_Click({    Invoke-BulkAction 'Stop' })
$btnRestartAll.Add_Click({ Invoke-BulkAction 'Restart' })
# ------------------------------------------------------------
# UNIFI API KEY SETTINGS
# ------------------------------------------------------------
function Update-UnifiKeyHint {
    $txtUnifiKeyHint.Text = if ([string]$script:UnifiConfig['ApiKeyEnc']) { 'Saved - enter a new key to replace' } else { 'No key saved' }
}
function Set-UnifiApiKey([System.Security.SecureString]$key, [bool]$remove) {
    $previous = [string]$script:UnifiConfig['ApiKeyEnc']
    if ($remove) { $encrypted = '' }
    elseif ($key -and $key.Length -gt 0) { $encrypted = ConvertFrom-SecureString $key }
    else { throw 'Enter an API key to save.' }
    $script:UnifiConfig['ApiKeyEnc'] = $encrypted
    try { Save-Config -ThrowOnError }
    catch { $script:UnifiConfig['ApiKeyEnc'] = $previous; throw }
}
function Get-UnifiApiKey {
    $encrypted = [string]$script:UnifiConfig['ApiKeyEnc']
    if (-not $encrypted) { throw 'Save a UniFi Network API key in Settings first.' }
    $secure = $null
    try {
        $secure = ConvertTo-SecureString $encrypted
        return (New-Object System.Net.NetworkCredential('', $secure)).Password
    } catch { throw 'Cannot decrypt the saved UniFi API key. Save it again in Settings using this Windows account.' }
    finally { if ($secure) { $secure.Dispose() } }
}
$btnUnifiKeySave.Add_Click({
    $secure = $pwdUnifiApiKey.SecurePassword
    try {
        Set-UnifiApiKey $secure $false
        $pwdUnifiApiKey.Clear()
        Update-UnifiKeyHint
        $txtUnifiKeyStatus.Text = 'API key saved.'
        $txtUnifiKeyStatus.Foreground = ColorBrush '#A6E3A1'
    } catch {
        $txtUnifiKeyStatus.Text = "Could not save API key: $($_.Exception.Message)"
        $txtUnifiKeyStatus.Foreground = ColorBrush '#F38BA8'
    } finally { $secure.Dispose() }
})
$btnUnifiKeyClear.Add_Click({
    if ([System.Windows.MessageBox]::Show('Remove the saved UniFi API key?', 'Remove API key', 'YesNo', 'Warning') -ne 'Yes') { return }
    try {
        Set-UnifiApiKey $null $true
        $pwdUnifiApiKey.Clear()
        Update-UnifiKeyHint
        $txtUnifiKeyStatus.Text = 'Saved API key removed.'
        $txtUnifiKeyStatus.Foreground = ColorBrush '#A6E3A1'
    } catch {
        $txtUnifiKeyStatus.Text = "Could not remove API key: $($_.Exception.Message)"
        $txtUnifiKeyStatus.Foreground = ColorBrush '#F38BA8'
    }
})
Update-UnifiKeyHint
# ------------------------------------------------------------
# ALERTS (SMTP) WIRING
# ------------------------------------------------------------
function Set-SmtpStatus([string]$text, [string]$hex) {
    $txtSmtpStatus.Text       = $text
    $txtSmtpStatus.Foreground = ColorBrush $hex
}
function Update-SmtpPwdHint {
    $txtPwdHint.Text = if ([string]$script:SmtpConfig['PasswordEnc']) { 'Saved - leave blank to keep' } else { '' }
}
function Initialize-SmtpUi {
    $c = $script:SmtpConfig
    $chkSmtpEnabled.IsChecked = [bool]$c['Enabled']
    $txtSmtpServer.Text       = [string]$c['Server']
    $txtSmtpPort.Text         = [string]$c['Port']
    $chkSmtpSsl.IsChecked     = [bool]$c['UseSsl']
    $txtSmtpUser.Text         = [string]$c['Username']
    $txtSmtpFrom.Text         = [string]$c['From']
    $txtSmtpTo.Text           = [string]$c['To']
    $txtSmtpThreshold.Text    = [string]$c['Threshold']
    $txtSmtpWindow.Text       = [string]$c['WindowMinutes']
    $txtSmtpCooldown.Text     = [string]$c['CooldownMinutes']
    Update-SmtpPwdHint
}
# Validates the fields and copies them into $script:SmtpConfig. Returns $null if OK, otherwise an error message.
function Apply-SmtpUi {
    $port = 0; $thr = 0; $win = 0; $cool = 0
    if (-not [int]::TryParse($txtSmtpPort.Text.Trim(), [ref]$port) -or $port -lt 1 -or $port -gt 65535) { return 'Port must be a number from 1 to 65535.' }
    if (-not [int]::TryParse($txtSmtpThreshold.Text.Trim(), [ref]$thr) -or $thr -lt 1)  { return 'Offline events must be 1 or more.' }
    if (-not [int]::TryParse($txtSmtpWindow.Text.Trim(), [ref]$win) -or $win -lt 1)     { return 'Minutes window must be 1 or more.' }
    if (-not [int]::TryParse($txtSmtpCooldown.Text.Trim(), [ref]$cool) -or $cool -lt 0) { return 'Cooldown must be 0 or more minutes.' }
    $enabled = [bool]$chkSmtpEnabled.IsChecked
    $server  = $txtSmtpServer.Text.Trim()
    $from    = $txtSmtpFrom.Text.Trim()
    $to      = $txtSmtpTo.Text.Trim()
    if ($enabled -and (-not $server -or -not $from -or -not $to)) { return 'Server, From and Send alerts to are required to enable alerts.' }
    try {
        if ($from) { [void](New-Object System.Net.Mail.MailAddress($from)) }
        foreach ($a in ($to -split '[;,]')) { if ($a.Trim()) { [void](New-Object System.Net.Mail.MailAddress($a.Trim())) } }
    } catch { return 'One of the email addresses is not valid.' }
    $c = $script:SmtpConfig
    $c['Enabled']         = $enabled
    $c['Server']          = $server
    $c['Port']            = $port
    $c['UseSsl']          = [bool]$chkSmtpSsl.IsChecked
    $c['Username']        = $txtSmtpUser.Text.Trim()
    $c['From']            = $from
    $c['To']              = $to
    $c['Threshold']       = $thr
    $c['WindowMinutes']   = $win
    $c['CooldownMinutes'] = $cool
    if (-not $c['Username']) {
        $c['PasswordEnc'] = ''
    } else {
        $securePassword = $pwdSmtp.SecurePassword
        try {
            if ($securePassword.Length -gt 0) {
                $c['PasswordEnc'] = ConvertFrom-SecureString $securePassword
            }
        } finally {
            $securePassword.Dispose()
        }
    }
    $pwdSmtp.Clear()
    return $null
}
$btnSmtpSave.Add_Click({
    $err = Apply-SmtpUi
    if ($err) { Set-SmtpStatus $err '#F38BA8'; return }
    Save-Config
    Update-SmtpPwdHint
    Set-SmtpStatus ("Saved at {0}" -f (Get-Date).ToString('HH:mm:ss')) '#A6E3A1'
})
$btnSmtpTest.Add_Click({
    $err = Apply-SmtpUi
    if ($err) { Set-SmtpStatus $err '#F38BA8'; return }
    $c = $script:SmtpConfig
    if (-not $c['Server'] -or -not $c['From'] -or -not $c['To']) {
        Set-SmtpStatus 'Fill in Server, From and Send alerts to first.' '#F38BA8'
        return
    }
    Save-Config
    Update-SmtpPwdHint
    Set-SmtpStatus 'Sending test email...' '#89B4FA'
    $window.Dispatcher.Invoke([Action]{}, [System.Windows.Threading.DispatcherPriority]::Render)
    $body = "This is a test email from the EMBED Services Dashboard on $env:COMPUTERNAME.`r`nSent: $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))`r`n`r`nIf you received this, SMTP alerts are set up correctly."
    $sendErr = Send-SmtpMessage -Subject "[EMBED] Test email from $env:COMPUTERNAME" -Body $body
    if ($sendErr) { Set-SmtpStatus "Test failed: $sendErr" '#F38BA8' }
    else          { Set-SmtpStatus ("Test email sent to {0} at {1}" -f $c['To'], (Get-Date).ToString('HH:mm:ss')) '#A6E3A1' }
})
Initialize-SmtpUi
# ------------------------------------------------------------
# SETTINGS TAB: GITHUB UPDATES
# ------------------------------------------------------------
# Background job. Reads version.json from the repo; if it is newer (and Download is on) it also fetches the script,
# checks that it parses as PowerShell and that it declares the version version.json promised.
$script:UpdateScript = {
    param($repo, $branch, $token, $currentVersion, $download, $isExe)
    $out = [ordered]@{ Ok = $false; Error = ''; Latest = ''; Notes = ''; Newer = $false; File = ''; Content = ''; ExeTemp = '' }
    function Get-GitHubText([string]$Repo, [string]$Branch, [string]$Path, [string]$Token) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $h = @{ 'User-Agent' = 'EMBED-Services-Dashboard'; 'Accept' = 'application/vnd.github.raw+json' }
        if ($Token) { $h['Authorization'] = "Bearer $Token" }
        $uri = 'https://api.github.com/repos/{0}/contents/{1}?ref={2}' -f $Repo, $Path, $Branch
        $r = Invoke-WebRequest -Uri $uri -Headers $h -UseBasicParsing -TimeoutSec 20
        $c = $r.Content
        if ($c -is [byte[]]) { $c = [Text.Encoding]::UTF8.GetString($c) }
        return ([string]$c).TrimStart([char]0xFEFF)
    }
    try {
        $vj = Get-GitHubText $repo $branch 'version.json' $token | ConvertFrom-Json
        $latest = [string]$vj.version
        if ($latest -notmatch '^\d+(\.\d+){1,3}$') { throw 'version.json does not contain a valid version number.' }
        $out.Latest = $latest
        $out.Notes  = [string]$vj.notes
        $out.Newer  = ([version]$latest -gt [version]$currentVersion)
        $out.Ok     = $true
        if ($out.Newer -and $download -and $isExe) {
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            $tag   = [string]$vj.releaseTag
            $asset = [string]$vj.exeAsset
            if ($tag -notmatch '^[A-Za-z0-9._-]+$') { throw 'version.json does not contain a valid releaseTag.' }
            if ($asset -notmatch '^[A-Za-z0-9._-]+\.exe$') { throw 'version.json does not name a valid exeAsset (.exe).' }
            $h = @{ 'User-Agent' = 'EMBED-Services-Dashboard'; 'Accept' = 'application/vnd.github+json' }
            if ($token) { $h['Authorization'] = "Bearer $token" }
            try { $rel = Invoke-RestMethod -Uri ('https://api.github.com/repos/{0}/releases/tags/{1}' -f $repo, $tag) -Headers $h -TimeoutSec 20 }
            catch { throw "GitHub has no published release tagged $tag yet. Publish the release with $asset attached, then try again." }
            $a = @($rel.assets | Where-Object { $_.name -eq $asset }) | Select-Object -First 1
            if (-not $a) { throw "Release $tag has no asset named $asset." }
            $expected = ''
            if ($a.PSObject.Properties['digest'] -and [string]$a.digest -match '^sha256:([0-9A-Fa-f]{64})$') { $expected = $Matches[1] }
            elseif ($vj.PSObject.Properties['exeSha256'] -and [string]$vj.exeSha256 -match '^[0-9A-Fa-f]{64}$') { $expected = [string]$vj.exeSha256 }
            if (-not $expected) { throw 'No SHA-256 is available for the release asset (GitHub digest or exeSha256 in version.json), so the update was cancelled.' }
            $tmp = Join-Path ([IO.Path]::GetTempPath()) ('EMBED_Dashboard_{0}_{1}.exe' -f $latest, [guid]::NewGuid().ToString('N'))
            $dh = @{ 'User-Agent' = 'EMBED-Services-Dashboard' }
            $dlUri = [string]$a.browser_download_url
            if ($token) { $dh['Authorization'] = "Bearer $token"; $dh['Accept'] = 'application/octet-stream'; $dlUri = [string]$a.url }
            Invoke-WebRequest -Uri $dlUri -Headers $dh -OutFile $tmp -UseBasicParsing -TimeoutSec 300
            $actual = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash
            $magic = [IO.File]::ReadAllBytes($tmp)[0..1]
            if ($actual -ne $expected -or $magic[0] -ne 0x4D -or $magic[1] -ne 0x5A) {
                Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
                throw 'The downloaded executable failed the SHA-256 check, so the update was cancelled.'
            }
            $out.File    = $asset
            $out.ExeTemp = $tmp
        } elseif ($out.Newer -and $download) {
            $file = [string]$vj.file
            if ($file -notmatch '^[A-Za-z0-9._-]+\.ps1$') { throw 'version.json does not name a valid .ps1 file.' }
            $content = Get-GitHubText $repo $branch $file $token
            $tokens = $null; $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseInput($content, [ref]$tokens, [ref]$errs)
            if ($errs -and $errs.Count -gt 0) { throw 'The downloaded file is not valid PowerShell, so the update was cancelled.' }
            $pat = '\$script:AppVersion\s*=\s*''' + [regex]::Escape($latest) + ''''
            if ($content -notmatch $pat) { throw "The downloaded file does not declare version $latest, so the update was cancelled." }
            $out.File    = $file
            $out.Content = $content
        }
    } catch {
        $out.Ok = $false
        $msg  = $_.Exception.Message
        $resp = $_.Exception.Response
        if ($resp) {
            $code = [int]$resp.StatusCode
            if ($code -eq 404) { $msg = 'Not found on GitHub. Check the repository name and branch, that version.json is in the repository, and that private repositories have a token.' }
            elseif ($code -eq 401 -or $code -eq 403) { $msg = 'GitHub refused access. Check the token (private repositories), or the rate limit was reached - try again later.' }
        }
        $out.Error = $msg
    }
    [PSCustomObject]$out
}
function Set-UpdateStatus([string]$text, [string]$hex) {
    $txtUpdStatus.Text       = $text
    $txtUpdStatus.Foreground = ColorBrush $hex
}
function Get-UpdateToken {
    $enc = [string]$script:UpdateConfig['TokenEnc']
    if (-not $enc) { return '' }
    try { return (New-Object System.Net.NetworkCredential('', (ConvertTo-SecureString $enc))).Password } catch { return '' }
}
function Initialize-UpdateUi {
    $c = $script:UpdateConfig
    $txtUpdVersion.Text      = "Installed version: $($script:AppVersion)"
    $txtUpdRepo.Text         = [string]$c['Repo']
    $txtUpdBranch.Text       = [string]$c['Branch']
    $chkUpdAuto.IsChecked    = [bool]$c['AutoCheck']
    $chkUpdInstall.IsChecked = [bool]$c['AutoInstall']
    $txtUpdTokenHint.Text    = ''
    if ([string]$c['TokenEnc']) { $txtUpdTokenHint.Text = 'Saved - leave blank to keep' }
}
# Validates the fields and copies them into $script:UpdateConfig. Returns $null if OK, otherwise an error message.
function Apply-UpdateUi {
    $repo = $txtUpdRepo.Text.Trim()
    $repo = $repo -replace '^https?://github\.com/', '' -replace '\.git$', '' -replace '/+$', ''
    $branch = $txtUpdBranch.Text.Trim()
    if (-not $branch) { $branch = 'main' }
    if ($repo -and $repo -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { return 'The repository must look like owner/name, for example mycompany/embed-dashboard.' }
    if ($branch -notmatch '^[A-Za-z0-9_./-]+$') { return 'The branch name has characters that are not allowed.' }
    $c = $script:UpdateConfig
    $c['Repo']        = $repo
    $c['Branch']      = $branch
    $c['AutoCheck']   = [bool]$chkUpdAuto.IsChecked
    $c['AutoInstall'] = [bool]$chkUpdInstall.IsChecked
    $secureToken = $pwdUpdToken.SecurePassword
    try {
        if ($secureToken.Length -gt 0) {
            $c['TokenEnc'] = ConvertFrom-SecureString $secureToken
        }
    } finally {
        $secureToken.Dispose()
    }
    $pwdUpdToken.Clear()
    return $null
}
function Start-UpdateCheck([bool]$Download) {
    if ($script:UpdateScan) { return }
    $c = $script:UpdateConfig
    if (-not [string]$c['Repo']) { return }
    $script:LastUpdateCheck = Get-Date
    try {
        $rs = [runspacefactory]::CreateRunspace()
        $rs.Open()
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddScript($script:UpdateScript.ToString()).AddArgument([string]$c['Repo']).AddArgument([string]$c['Branch']).AddArgument((Get-UpdateToken)).AddArgument([string]$script:AppVersion).AddArgument($Download).AddArgument([bool]$script:ExePath)
        $script:UpdateScan = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnUpdCheck.IsEnabled = $false
    } catch {
        $script:UpdateScan = $null
        $btnUpdCheck.IsEnabled = $true
        Set-UpdateStatus "Could not start the update check: $($_.Exception.Message)" '#F38BA8'
    }
}
function Install-UpdateContent([string]$Content, [string]$NewVersion) {
    $path = [string]$script:SelfPath
    if (-not $path -or -not (Test-Path -LiteralPath $path)) {
        Set-UpdateStatus 'Updates need the dashboard to be run from a saved .ps1 file.' '#F38BA8'
        return
    }
    try {
        $dir = Split-Path $path -Parent
        $bk  = Join-Path $dir 'Backups'
        if (-not (Test-Path -LiteralPath $bk)) { [void](New-Item -ItemType Directory -Path $bk) }
        $stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
        $bkName = '{0}_v{1}_{2}.bak' -f [IO.Path]::GetFileNameWithoutExtension($path), $script:AppVersion, $stamp
        Copy-Item -LiteralPath $path -Destination (Join-Path $bk $bkName)
        Get-ChildItem -LiteralPath $bk -Filter '*.bak' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 5 | Remove-Item -Force
        $text = ($Content -replace "`r`n", "`n") -replace "`n", "`r`n"
        $tmp  = "$path.new"
        [IO.File]::WriteAllText($tmp, $text, (New-Object System.Text.UTF8Encoding($true)))
        Move-Item -LiteralPath $tmp -Destination $path -Force
    } catch {
        Set-UpdateStatus "Update failed: $($_.Exception.Message)" '#F38BA8'
        return
    }
    Set-UpdateStatus "Updated to v$NewVersion - restarting..." '#A6E3A1'
    try { $script:TrayIcon.Visible = $false; $script:TrayIcon.Dispose() } catch {}
    Start-Process powershell -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$path`""
    [Environment]::Exit(0)
}
function Install-UpdateExe([string]$TempExe, [string]$NewVersion) {
    $exe = [string]$script:ExePath
    if (-not $exe -or -not (Test-Path -LiteralPath $TempExe)) {
        Set-UpdateStatus 'Update failed: the downloaded executable is missing.' '#F38BA8'
        return
    }
    try {
        $dir = Split-Path $exe -Parent
        $bk  = Join-Path $dir 'Backups'
        if (-not (Test-Path -LiteralPath $bk)) { [void](New-Item -ItemType Directory -Path $bk) }
        $bkName = '{0}_v{1}_{2}.bak' -f [IO.Path]::GetFileNameWithoutExtension($exe), $script:AppVersion, (Get-Date).ToString('yyyyMMdd_HHmmss')
        Copy-Item -LiteralPath $exe -Destination (Join-Path $bk $bkName)
        Get-ChildItem -LiteralPath $bk -Filter '*.bak' | Sort-Object LastWriteTime -Descending | Select-Object -Skip 5 | Remove-Item -Force
        # A running exe cannot overwrite itself: a hidden helper waits for this process to exit, swaps the file, then restarts it.
        $helper = Join-Path ([IO.Path]::GetTempPath()) ('EMBED_Update_{0}.ps1' -f [guid]::NewGuid().ToString('N'))
        $lines = @(
            'param([int]$ProcId, [string]$Src, [string]$Dst)'
            'try { Wait-Process -Id $ProcId -Timeout 60 -ErrorAction SilentlyContinue } catch {}'
            'for ($i = 0; $i -lt 30; $i++) {'
            '    try { Copy-Item -LiteralPath $Src -Destination $Dst -Force -ErrorAction Stop; break } catch { Start-Sleep -Seconds 1 }'
            '}'
            'Remove-Item -LiteralPath $Src -Force -ErrorAction SilentlyContinue'
            'Start-Process -FilePath $Dst'
            'Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue'
        )
        [IO.File]::WriteAllText($helper, ($lines -join "`r`n"), (New-Object System.Text.UTF8Encoding($true)))
        $argList = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}" -ProcId {1} -Src "{2}" -Dst "{3}"' -f $helper, $PID, $TempExe, $exe
        Start-Process powershell -WindowStyle Hidden -ArgumentList $argList
    } catch {
        Set-UpdateStatus "Update failed: $($_.Exception.Message)" '#F38BA8'
        return
    }
    Set-UpdateStatus "Updated to v$NewVersion - restarting..." '#A6E3A1'
    try { $script:TrayIcon.Visible = $false; $script:TrayIcon.Dispose() } catch {}
    [Environment]::Exit(0)
}
function Complete-UpdateCheck {
    $scan = $script:UpdateScan
    $script:UpdateScan = $null
    $btnUpdCheck.IsEnabled = $true
    $res = $null
    try { $res = @($scan.PS.EndInvoke($scan.Handle)) | Select-Object -First 1 }
    catch { Set-UpdateStatus "Update check failed: $($_.Exception.Message)" '#F38BA8'; return }
    finally { try { $scan.PS.Dispose(); $scan.RS.Close(); $scan.RS.Dispose() } catch {} }
    if (-not $res) { Set-UpdateStatus 'The update check returned nothing.' '#F38BA8'; return }
    if (-not $res.Ok) {
        if ($res.Newer) { $btnUpdInstall.Visibility = 'Visible' }
        Set-UpdateStatus "Update check failed: $($res.Error)" '#F38BA8'
        return
    }
    if (-not $res.Newer) {
        $btnUpdInstall.Visibility = 'Collapsed'
        $script:UpdateInfo = $null
        Set-UpdateStatus ("You are up to date (v{0}). Last checked {1}." -f $script:AppVersion, (Get-Date).ToString('HH:mm:ss')) '#A6E3A1'
        return
    }
    $script:UpdateInfo = $res
    $btnUpdInstall.Visibility = 'Visible'
    $note = ''
    if ($res.Notes) { $note = " - $($res.Notes)" }
    Set-UpdateStatus "Update available: v$($res.Latest)$note" '#F9E2AF'
    if ($res.ExeTemp) {
        Install-UpdateExe ([string]$res.ExeTemp) ([string]$res.Latest)
    } elseif ($res.Content) {
        Install-UpdateContent ([string]$res.Content) ([string]$res.Latest)
    } elseif ($script:UpdateNotified -ne [string]$res.Latest) {
        $script:UpdateNotified = [string]$res.Latest
        try { $script:TrayIcon.ShowBalloonTip(6000, 'EMBED Services Dashboard', "Update v$($res.Latest) is available (Settings tab).", [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
    }
}
$btnUpdSave.Add_Click({
    $err = Apply-UpdateUi
    if ($err) { Set-UpdateStatus $err '#F38BA8'; return }
    Save-AllConfig
    Initialize-UpdateUi
    Set-UpdateStatus ("Saved at {0}" -f (Get-Date).ToString('HH:mm:ss')) '#A6E3A1'
})
$btnUpdCheck.Add_Click({
    $err = Apply-UpdateUi
    if ($err) { Set-UpdateStatus $err '#F38BA8'; return }
    Save-AllConfig
    Initialize-UpdateUi
    if (-not [string]$script:UpdateConfig['Repo']) { Set-UpdateStatus 'Enter the GitHub repository first.' '#F38BA8'; return }
    if ($script:UpdateScan) { Set-UpdateStatus 'A check is already running...' '#89B4FA'; return }
    Set-UpdateStatus 'Checking GitHub...' '#89B4FA'
    Start-UpdateCheck $false
})
$btnUpdInstall.Add_Click({
    $info = $script:UpdateInfo
    if (-not $info) { return }
    $ans = [System.Windows.MessageBox]::Show("Install version $($info.Latest) now?`r`nThe dashboard will restart, and the current version is backed up first.", 'Install update', 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }
    Set-UpdateStatus 'Downloading and checking the update...' '#89B4FA'
    Start-UpdateCheck $true
})
$chkDscAuto.Add_Click({
    $script:AutoAddDiscovered = [bool]$chkDscAuto.IsChecked
    Save-AllConfig
})
$chkDscAuto.IsChecked = [bool]$script:AutoAddDiscovered
Initialize-UpdateUi
# ------------------------------------------------------------
# SUPPORT SNAPSHOT
# ------------------------------------------------------------
$script:SnapshotScript = {
    param($workDir, $zipPath, $sqlServer, $ecsDir, $dataRoot, $svcNames)
    $ErrorActionPreference = 'Stop'
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function Save-Section([string]$File, [scriptblock]$Block) {
        $path = Join-Path $workDir $File
        try   { & $Block | Out-File -FilePath $path -Encoding UTF8 -Width 400 }
        catch { "Could not collect this section: $(Get-Deepest $_)" | Out-File -FilePath $path -Encoding UTF8 }
    }
    function Invoke-SqlRows([string]$Sql) {
        $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$sqlServer;Database=master;Integrated Security=SSPI;TrustServerCertificate=True;Connect Timeout=5"
        try {
            $cn.Open()
            $cmd = $cn.CreateCommand(); $cmd.CommandText = $Sql; $cmd.CommandTimeout = 20
            $dt = New-Object System.Data.DataTable
            $dt.Load($cmd.ExecuteReader())
            foreach ($r in $dt.Rows) {
                $o = [ordered]@{}
                foreach ($c in $dt.Columns) { $o[$c.ColumnName] = $r[$c] }
                [PSCustomObject]$o
            }
        } finally { $cn.Dispose() }
    }
    Save-Section '02_Service_Details.txt' {
        Get-CimInstance Win32_Service | Where-Object { $svcNames -contains $_.Name } |
            Select-Object Name, DisplayName, State, StartMode, StartName, ExitCode, ProcessId, PathName | Format-List
    }
    Save-Section '03_System.txt' {
        $os  = Get-CimInstance Win32_OperatingSystem
        $cs  = Get-CimInstance Win32_ComputerSystem
        $cpu = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
        $up  = (Get-Date) - $os.LastBootUpTime
        $reboot = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
                  (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired')
        $ts = 'unknown'
        try { $ts = (& w32tm /query /source 2>&1 | Out-String).Trim() } catch {}
        [PSCustomObject]@{
            Computer      = $env:COMPUTERNAME
            Domain        = $cs.Domain
            OS            = "$($os.Caption) (build $($os.BuildNumber))"
            LastBoot      = $os.LastBootUpTime
            Uptime        = '{0}d {1}h {2}m' -f $up.Days, $up.Hours, $up.Minutes
            CpuLoadPct    = $cpu
            RamUsedPct    = [math]::Round((1 - $os.FreePhysicalMemory / $os.TotalVisibleMemorySize) * 100, 1)
            PendingReboot = $reboot
            TimeSource    = $ts
            LocalTime     = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
        } | Format-List
        Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' |
            Select-Object DeviceID,
                @{n='SizeGB';e={ [math]::Round($_.Size / 1GB, 1) }},
                @{n='FreeGB';e={ [math]::Round($_.FreeSpace / 1GB, 1) }},
                @{n='FreePct';e={ if ($_.Size) { [math]::Round($_.FreeSpace / $_.Size * 100, 1) } else { 0 } }} |
            Format-Table -AutoSize
    }
    Save-Section '04_Event_Errors_24h.txt' {
        try {
            Get-WinEvent -FilterHashtable @{ LogName = 'Application','System'; Level = 1,2; StartTime = (Get-Date).AddHours(-24) } -MaxEvents 300 |
                Select-Object TimeCreated, LogName, ProviderName, Id, @{n='Message';e={ ([string]$_.Message -replace '\s+', ' ') }} | Format-List
        } catch {
            if ((Get-Deepest $_) -like '*No events were found*') { 'No errors or critical events in the last 24 hours.' } else { throw }
        }
    }
    Save-Section '05_EMBED_SQL_Events_7d.txt' {
        $rx = (@($svcNames | ForEach-Object { [regex]::Escape($_) }) + 'EMBED', 'ECS', 'MSSQL') -join '|'
        try {
            $ev = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application','System'; Level = 1,2,3; StartTime = (Get-Date).AddDays(-7) } -MaxEvents 5000 |
                Where-Object { $_.ProviderName -match $rx -or ($_.ProviderName -eq 'Service Control Manager' -and [string]$_.Message -match $rx) })
            if ($ev.Count -eq 0) { 'No EMBED / SQL related warnings or errors in the last 7 days.' }
            else { $ev | Select-Object TimeCreated, LevelDisplayName, ProviderName, Id, @{n='Message';e={ ([string]$_.Message -replace '\s+', ' ') }} | Format-List }
        } catch {
            if ((Get-Deepest $_) -like '*No events were found*') { 'No warnings or errors in the last 7 days.' } else { throw }
        }
    }
    Save-Section '06_SQL.txt' {
        "SQL Server: $sqlServer"; ''
        '=== Version ==='
        Invoke-SqlRows "SELECT @@SERVERNAME AS ServerName, SERVERPROPERTY('Edition') AS Edition, SERVERPROPERTY('ProductVersion') AS Version, SERVERPROPERTY('ProductLevel') AS Level" | Format-List
        '=== Database file sizes (MB)  - Express edition data files max out at 10 GB ==='
        Invoke-SqlRows "SELECT DB_NAME(database_id) AS DbName, type_desc AS FileType, CAST(SUM(CAST(size AS bigint)) * 8 / 1024.0 AS decimal(12,1)) AS SizeMB FROM sys.master_files GROUP BY database_id, type_desc ORDER BY DbName, FileType" | Format-Table -AutoSize
        '=== Last full backup ==='
        Invoke-SqlRows "SELECT d.name AS DbName, d.recovery_model_desc AS Recovery, MAX(b.backup_finish_date) AS LastFullBackup FROM sys.databases d LEFT JOIN msdb.dbo.backupset b ON b.database_name = d.name AND b.type = 'D' GROUP BY d.name, d.recovery_model_desc ORDER BY d.name" | Format-Table -AutoSize
        '=== Blocked sessions right now ==='
        $blk = @(Invoke-SqlRows "SELECT r.session_id, r.blocking_session_id, r.wait_type, r.wait_time AS WaitMs, DB_NAME(r.database_id) AS DbName, r.command FROM sys.dm_exec_requests r WHERE r.blocking_session_id <> 0")
        if ($blk.Count -eq 0) { 'None' } else { $blk | Format-Table -AutoSize }
    }
    Save-Section '07_Listening_Ports.txt' {
        $procs = @{}; foreach ($p in Get-Process) { $procs[$p.Id] = $p.ProcessName }
        Get-NetTCPConnection -State Listen | Sort-Object LocalPort -Unique |
            Select-Object LocalAddress, LocalPort, OwningProcess, @{n='Process';e={ $procs[[int]$_.OwningProcess] }} | Format-Table -AutoSize
    }
    Save-Section '08_EMBED_Versions.txt' {
        "Folder: $ecsDir"
        Get-ChildItem -LiteralPath $ecsDir -File | Where-Object { $_.Extension -in '.exe', '.dll' } |
            Select-Object Name, @{n='FileVersion';e={ $_.VersionInfo.FileVersion }}, LastWriteTime | Sort-Object Name | Format-Table -AutoSize
    }
    # Tail of the most recently written EMBED log files (last 48 h)
    try {
        $logOut = Join-Path $workDir 'Logs'
        New-Item -ItemType Directory -Path $logOut -Force | Out-Null
        $cut = (Get-Date).AddHours(-48)
        $recent = @(Get-ChildItem -Path (Join-Path $ecsDir '*') -Recurse -File -Include *.log, *.txt -ErrorAction SilentlyContinue |
            Where-Object { $_.LastWriteTime -gt $cut -and $_.FullName -notlike "$dataRoot*" } |
            Sort-Object LastWriteTime -Descending | Select-Object -First 8)
        foreach ($f in $recent) {
            $dest = Join-Path $logOut ('{0}__{1}' -f $f.Directory.Name, $f.Name)
            try   { Get-Content -LiteralPath $f.FullName -Tail 3000 | Out-File -FilePath $dest -Encoding UTF8 -Width 1000 }
            catch { "Could not read $($f.FullName): $(Get-Deepest $_)" | Out-File -FilePath $dest -Encoding UTF8 }
        }
        if ($recent.Count -eq 0) { "No .log/.txt files changed in the last 48 hours under $ecsDir" | Out-File (Join-Path $logOut 'none.txt') -Encoding UTF8 }
    } catch { "Log copy failed: $(Get-Deepest $_)" | Out-File (Join-Path $workDir 'Logs_error.txt') -Encoding UTF8 }

    Compress-Archive -Path (Join-Path $workDir '*') -DestinationPath $zipPath -Force
    Remove-Item -LiteralPath $workDir -Recurse -Force
    $zipPath
}
# Keeps the newest KeepCount snapshots, deletes anything older than MaxAgeDays (0 = no age limit). Returns how many were deleted.
function Remove-OldSnapshots {
    if (-not (Test-Path -LiteralPath $script:SnapshotRoot)) { return 0 }
    $keep = [int]$script:SnapshotConfig['KeepCount']
    $days = [int]$script:SnapshotConfig['MaxAgeDays']
    $cutoff  = (Get-Date).AddDays(-$days)
    $removed = 0
    $all = @(Get-ChildItem -LiteralPath $script:SnapshotRoot -Filter 'Snapshot_*.zip' | Sort-Object LastWriteTime -Descending)
    for ($i = 0; $i -lt $all.Count; $i++) {
        if ($i -ge $keep -or ($days -gt 0 -and $all[$i].LastWriteTime -lt $cutoff)) {
            try { Remove-Item -LiteralPath $all[$i].FullName -Force; $removed++ } catch {}
        }
    }
    # leftovers from a snapshot that crashed half-way
    Get-ChildItem -LiteralPath $script:SnapshotRoot -Directory -Filter 'work_*' |
        Where-Object { $_.LastWriteTime -lt (Get-Date).AddHours(-1) } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    return $removed
}
function Remove-OldHistoryLogs {
    if (-not (Test-Path -LiteralPath $script:HistoryDir)) { return }
    $cut = (Get-Date).AddDays(-$script:HistoryDays)
    Get-ChildItem -LiteralPath $script:HistoryDir -Filter 'History_*.csv' |
        Where-Object { $_.LastWriteTime -lt $cut } | Remove-Item -Force -ErrorAction SilentlyContinue
}
function Start-Snapshot {
    if ($script:SnapshotJob) { $statusBar.Text = 'A snapshot is already being built...'; return }
    try {
        $stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
        if (-not (Test-Path -LiteralPath $script:SnapshotRoot)) { New-Item -ItemType Directory -Path $script:SnapshotRoot -Force | Out-Null }
        $work = Join-Path $script:SnapshotRoot "work_$stamp"
        New-Item -ItemType Directory -Path $work -Force | Out-Null
        $zip = Join-Path $script:SnapshotRoot ('Snapshot_{0}_{1}.zip' -f $env:COMPUTERNAME, $stamp)

        # What the dashboard sees right now (quick, done here)
        $svc = foreach ($d in $script:ServiceDefs) {
            $st = $script:ServiceCache[$d.Name]
            if (-not $st) { $st = Get-SafeServiceStatus $d.Name }
            $mon = 'On'
            if ($script:DisabledServices.ContainsKey($d.Name)) { $mon = 'Off (user)' }
            elseif ($script:AutoOff.ContainsKey($d.Name))      { $mon = 'Off (not installed)' }
            [PSCustomObject]@{ Service = $d.Display; Name = $d.Name; Group = $d.Group; Status = $st.Status; StartType = $st.StartType; Monitoring = $mon; Error = $st.Error }
        }
        $svc | Export-Csv (Join-Path $work '01_Services.csv') -NoTypeInformation -Encoding UTF8
        @($script:HistoryList) | Export-Csv (Join-Path $work '09_History_ThisSession.csv') -NoTypeInformation -Encoding UTF8
        @($script:Devices) | Select-Object Name, Status, CurrentIP, LastKnownIP, LastSeen, Detail |
            Export-Csv (Join-Path $work '10_Devices.csv') -NoTypeInformation -Encoding UTF8
        @(
            "EMBED Services Dashboard support snapshot",
            "Dashboard version: $($script:AppVersion)",
            "Server:            $env:COMPUTERNAME",
            "Created:           $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))",
            "Created by:        $env:USERDOMAIN\$env:USERNAME",
            "",
            (Get-DbVersionText)
        ) | Set-Content (Join-Path $work '00_README.txt') -Encoding UTF8
        # The slow parts run in the background so the window doesn't freeze
        $names = [string[]]@($script:ServiceDefs | ForEach-Object { $_.Name })
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:SnapshotScript.ToString()).AddArgument($work).AddArgument($zip).AddArgument($script:GuruSqlServer).AddArgument($script:EcsDir).AddArgument($script:DataRoot).AddArgument($names)
        $script:SnapshotJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnSnapshot.IsEnabled = $false
        $statusBar.Text = 'Building support snapshot (about 10-30 seconds)...'
    } catch {
        $script:SnapshotJob = $null
        $btnSnapshot.IsEnabled = $true
        $statusBar.Text = "Snapshot failed: $($_.Exception.Message)"
    }
}
function Complete-Snapshot {
    $job = $script:SnapshotJob
    $script:SnapshotJob = $null
    $btnSnapshot.IsEnabled = $true
    $zip = $null
    try     { $zip = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $statusBar.Text = "Snapshot failed: $($_.Exception.Message)"; return }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $zip -or -not (Test-Path -LiteralPath ([string]$zip))) { $statusBar.Text = 'Snapshot failed: no zip was created.'; return }
    $removed = Remove-OldSnapshots
    try { [System.Windows.Clipboard]::SetText([string]$zip) } catch {}
    Start-Process explorer.exe -ArgumentList "/select,`"$zip`""
    $statusBar.Text = "Snapshot saved (path copied to clipboard). $removed old snapshot(s) removed."
}
function Set-SnapStatus([string]$text, [string]$hex) { $txtSnapStatus.Text = $text; $txtSnapStatus.Foreground = ColorBrush $hex }
function Initialize-SnapshotUi {
    $txtSnapKeep.Text  = [string]$script:SnapshotConfig['KeepCount']
    $txtSnapDays.Text  = [string]$script:SnapshotConfig['MaxAgeDays']
    $txtSqlServer.Text = [string]$script:GuruSqlServer
}
function Update-SqlMaintenancePlan {
    $directory = ([string]$script:SqlMaintenanceConfig['BackupDirectory']).TrimEnd('\')
    $logName = [string]$script:SqlMaintenanceConfig['LogicalLogName']
    $target = [int]$script:SqlMaintenanceConfig['ShrinkTargetMB']
    $growth = [int]$script:SqlMaintenanceConfig['GrowthMB']
    $txtSqlMaintenancePlan.Text = "Backs up ECS7 to $directory\ECS7_Log.trn, shrinks $logName to $target MB, then sets $growth MB growth and a 10,240 MB maximum."
}
function Initialize-SqlMaintenanceUi {
    $txtSqlLogicalLogName.Text = [string]$script:SqlMaintenanceConfig['LogicalLogName']
    $txtSqlShrinkTarget.Text = [string]$script:SqlMaintenanceConfig['ShrinkTargetMB']
    $txtSqlGrowthMb.Text = [string]$script:SqlMaintenanceConfig['GrowthMB']
    $txtSqlBackupDirectory.Text = [string]$script:SqlMaintenanceConfig['BackupDirectory']
    $txtSqlFullBackupAge.Text = [string]$script:ShrinkConfig['FullBackupMin']
    Update-SqlMaintenancePlan
}
Initialize-SqlMaintenanceUi
function Set-SqlMaintenanceSettingsStatus([string]$text, [string]$hex) {
    $txtSqlMaintenanceSettingsStatus.Text = $text
    $txtSqlMaintenanceSettingsStatus.Foreground = ColorBrush $hex
}
$btnSqlMaintenanceSave.Add_Click({
    $logName = $txtSqlLogicalLogName.Text.Trim()
    if (-not $logName -or $logName.Length -gt 128 -or $logName -match '[\x00-\x1F]') {
        Set-SqlMaintenanceSettingsStatus 'Logical log file name must be 1 to 128 characters and contain no control characters.' '#F38BA8'
        return
    }
    $target = 0
    if (-not [int]::TryParse($txtSqlShrinkTarget.Text.Trim(), [ref]$target) -or $target -lt 1 -or $target -gt 10240) {
        Set-SqlMaintenanceSettingsStatus 'Shrink target must be a whole number from 1 to 10240 MB.' '#F38BA8'
        return
    }
    $growth = 0
    if (-not [int]::TryParse($txtSqlGrowthMb.Text.Trim(), [ref]$growth) -or $growth -lt 1 -or $growth -gt 10240) {
        Set-SqlMaintenanceSettingsStatus 'File growth must be a whole number from 1 to 10240 MB.' '#F38BA8'
        return
    }
    $directory = $txtSqlBackupDirectory.Text.Trim().TrimEnd('\')
    $isDrivePath = $directory -match '^[A-Za-z]:\\'
    $isUncPath = $directory -match '^\\\\[^\\]+\\[^\\]+'
    if (-not ($isDrivePath -or $isUncPath) -or $directory -match '[\r\n]') {
        Set-SqlMaintenanceSettingsStatus 'Enter an absolute drive or UNC directory on the SQL Server host.' '#F38BA8'
        return
    }
    $fullBackupAge = 0
    if (-not [int]::TryParse($txtSqlFullBackupAge.Text.Trim(), [ref]$fullBackupAge) -or $fullBackupAge -lt 5 -or $fullBackupAge -gt 1440) {
        Set-SqlMaintenanceSettingsStatus 'Full backup age must be a whole number from 5 to 1440 minutes.' '#F38BA8'
        return
    }
    $script:SqlMaintenanceConfig['LogicalLogName'] = $logName
    $script:SqlMaintenanceConfig['ShrinkTargetMB'] = $target
    $script:SqlMaintenanceConfig['GrowthMB'] = $growth
    $script:SqlMaintenanceConfig['BackupDirectory'] = $directory
    $script:ShrinkConfig['FullBackupMin'] = $fullBackupAge
    Save-AllConfig
    Update-SqlMaintenancePlan
    Set-SqlMaintenanceSettingsStatus ("Saved at {0}. Backup file: ECS7_Log.trn." -f (Get-Date).ToString('HH:mm:ss')) '#A6E3A1'
})
$btnSnapshot.Add_Click({ Start-Snapshot })
$btnSnapSave.Add_Click({
    $k = 0; $dd = 0
    if (-not [int]::TryParse($txtSnapKeep.Text.Trim(), [ref]$k) -or $k -lt 1 -or $k -gt 100)  { Set-SnapStatus 'Keep must be a number from 1 to 100.' '#F38BA8'; return }
    if (-not [int]::TryParse($txtSnapDays.Text.Trim(), [ref]$dd) -or $dd -lt 0 -or $dd -gt 365) { Set-SnapStatus 'Days must be a number from 0 to 365.' '#F38BA8'; return }
    $sql = $txtSqlServer.Text.Trim()
    if (-not $sql) { $sql = 'localhost' }
    if ($sql -notmatch '^[A-Za-z0-9._\\,-]+$') { Set-SnapStatus 'SQL Server name has characters that are not allowed.' '#F38BA8'; return }
    $script:SnapshotConfig['KeepCount']  = $k
    $script:SnapshotConfig['MaxAgeDays'] = $dd
    $script:GuruSqlServer = $sql
    Save-AllConfig
    $n = Remove-OldSnapshots
    Start-DbVersionCheck
    Set-SnapStatus ("Saved at {0}. {1} old snapshot(s) removed." -f (Get-Date).ToString('HH:mm:ss'), $n) '#A6E3A1'
})
$btnSnapOpen.Add_Click({
    if (-not (Test-Path -LiteralPath $script:SnapshotRoot)) { New-Item -ItemType Directory -Path $script:SnapshotRoot -Force | Out-Null }
    Start-Process explorer.exe -ArgumentList "`"$($script:SnapshotRoot)`""
})
# ------------------------------------------------------------
# REMOTE SERVICES (control EMBED services on another PC)
# ------------------------------------------------------------
$dgRemote.ItemsSource = $script:RemoteList
# v2.23: which station services the Remote panel shows (matched on service name or display name)
$script:RemoteServicePatterns = @('TeamViewer*', 'AnyDesk*', 'Spooler')
# Background job: optional Stop/Start/Restart of $targets (in order; stop runs in reverse), then reads the status of every EMBED service.
$script:RemoteSvcScript = {
    param($computer, $action, $targets, $queryNames)
    Add-Type -AssemblyName System.ServiceProcess
    $timeout = [TimeSpan]::FromSeconds(60)
    $log = @()
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; return $e }
    function New-Log($n, $result, $note) { [PSCustomObject]@{ Name = $n; Result = $result; Note = $note } }

    # Quick reachability check so a dead PC fails in seconds instead of hanging on RPC timeouts
    $reach = $false
    foreach ($port in 445, 135) {
        $tc = New-Object System.Net.Sockets.TcpClient
        try { $t = $tc.ConnectAsync($computer, $port); if ($t.Wait(2000) -and $tc.Connected) { $reach = $true } } catch {} finally { $tc.Close() }
        if ($reach) { break }
    }
    if (-not $reach) {
        return [PSCustomObject]@{ Computer = $computer; Rows = @(); Log = @(); ConnectError = 'No answer on ports 445/135' }
    }

    if ($action -eq 'Stop' -or $action -eq 'Restart') {
        $rev = @($targets); [array]::Reverse($rev)
        foreach ($n in $rev) {
            try {
                $sc = New-Object System.ServiceProcess.ServiceController($n, $computer)
                if ($sc.Status -eq 'Stopped') { $log += New-Log $n 'Skipped' 'Already stopped' }
                else { $sc.Stop(); $sc.WaitForStatus('Stopped', $timeout); $log += New-Log $n 'Stopped' '' }
                $sc.Dispose()
            } catch { $log += New-Log $n 'Failed' ('Stop: ' + (Get-Deepest $_).Message) }
        }
    }
    if ($action -eq 'Start' -or $action -eq 'Restart') {
        foreach ($n in @($targets)) {
            try {
                $sc = New-Object System.ServiceProcess.ServiceController($n, $computer)
                if ($sc.StartType -eq 'Disabled')  { $log += New-Log $n 'Skipped' 'Service is Disabled' }
                elseif ($sc.Status -eq 'Running')  { $log += New-Log $n 'Skipped' 'Already running' }
                else { $sc.Start(); $sc.WaitForStatus('Running', $timeout); $log += New-Log $n 'Started' '' }
                $sc.Dispose()
            } catch { $log += New-Log $n 'Failed' ('Start: ' + (Get-Deepest $_).Message) }
        }
    }
    # $queryNames holds wildcard patterns (e.g. 'TeamViewer*') matched on service name or display name
    $rows = @()
    try {
        foreach ($sc in [System.ServiceProcess.ServiceController]::GetServices($computer)) {
            $hit = $false
            foreach ($p in @($queryNames)) { if ($sc.ServiceName -like $p -or $sc.DisplayName -like $p) { $hit = $true } }
            if ($hit) {
                $rows += [PSCustomObject]@{ Name = $sc.ServiceName; Display = $sc.DisplayName; Status = $sc.Status.ToString(); StartType = $sc.StartType.ToString(); Detail = '' }
            }
            $sc.Dispose()
        }
    } catch {
        $rows += [PSCustomObject]@{ Name = ''; Display = ''; Status = 'Error'; StartType = ''; Detail = (Get-Deepest $_).Message }
    }
    try {
        $processes = @(Get-WmiObject -Class Win32_Process -ComputerName $computer -Filter "Name = 'AnyDesk.exe'" -ErrorAction Stop)
        if ($processes.Count -gt 0) {
            $pids = (@($processes | ForEach-Object { $_.ProcessId }) -join ', ')
            $rows += [PSCustomObject]@{
                Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Running'
                StartType = 'Process'; Detail = "PID: $pids. Process-only check; service controls do not apply."
                IsProcess = $true
            }
        } else {
            $rows += [PSCustomObject]@{
                Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Not running'
                StartType = 'Process'; Detail = 'Process-only check; service controls do not apply.'
                IsProcess = $true
            }
        }
    } catch {
        $rows += [PSCustomObject]@{
            Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Error'
            StartType = 'Process'; Detail = "Could not query remote process: $((Get-Deepest $_).Message)"
            IsProcess = $true
        }
    }
    $connErr = ''
    $first = @($rows | Where-Object { $_.Status -eq 'Error' -and -not $_.Name }) | Select-Object -First 1
    if ($first) { $connErr = $first.Detail }
    [PSCustomObject]@{ Computer = $computer; Rows = $rows; Log = $log; ConnectError = $connErr }
}
function Set-RemoteStatus([string]$text, [string]$hex) { $txtRemStatus.Text = $text; $txtRemStatus.Foreground = ColorBrush $hex }
function Set-RemoteButtons([bool]$on) {
    foreach ($b in @($btnRemLoad, $btnRemStart, $btnRemStop, $btnRemRestart, $btnRemStack)) { $b.IsEnabled = $on }
}
function Get-RemoteHint([string]$msg) {
    if ($msg -match 'Access is denied')                                  { return ' - your account is not an administrator on that PC.' }
    if ($msg -match 'RPC server is unavailable|network path|445/135')    { return ' - the PC is off, the name/IP is wrong, or its firewall blocks Remote Service Management.' }
    if ($msg -match 'Time out|timed out')                                { return ' - the service did not finish within 60 seconds. Load again in a moment to check.' }
    return ''
}
function Get-RemoteHostFor($dev) {
    if ($dev.Status -in @('Online (no DNS)', 'Unresolved') -and $dev.LastKnownIP) { return [string]$dev.LastKnownIP }
    return [string]$dev.Name
}
function Start-RemoteJob([string]$Action, [string[]]$Targets) {
    $computer = $txtRemHost.Text.Trim()
    if (-not $computer) { Set-RemoteStatus 'Enter a computer name or IP first.' '#F38BA8'; return }
    if ($computer -notmatch '^[A-Za-z0-9._-]+$') { Set-RemoteStatus 'Use letters, numbers, dots, dashes or underscores only.' '#F38BA8'; return }
    if ($script:RemoteJob) { Set-RemoteStatus 'Still working on the last request...' '#89B4FA'; return }
    $names = [string[]]$script:RemoteServicePatterns   # TeamViewer, AnyDesk, and Print Spooler
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:RemoteSvcScript.ToString()).AddArgument($computer).AddArgument($Action).AddArgument([string[]]@($Targets)).AddArgument($names)
        $script:RemoteJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Action = $Action }
        Set-RemoteButtons $false
        $verb = @{ Query = 'Loading services'; Start = 'Starting'; Stop = 'Stopping'; Restart = 'Restarting' }[$Action]
        Set-RemoteStatus "$verb on $computer..." '#89B4FA'
    } catch {
        $script:RemoteJob = $null
        Set-RemoteButtons $true
        Set-RemoteStatus "Could not start: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-RemoteJob {
    $job = $script:RemoteJob
    $script:RemoteJob = $null
    Set-RemoteButtons $true
    $res = $null
    try     { $res = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { Set-RemoteStatus "Failed: $($_.Exception.Message)" '#F38BA8'; return }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $res) { Set-RemoteStatus 'The request returned nothing.' '#F38BA8'; return }

    $display = @{}; foreach ($d in $script:ServiceDefs) { $display[$d.Name] = $d.Display }
    foreach ($r in @($res.Rows)) { if ($r.Name) { $display[$r.Name] = $r.Display } }
    foreach ($l in @($res.Log)) {
        Add-HistoryEntry -ServiceName "$($res.Computer): $($display[$l.Name])" -Group 'Remote' -OldStatus '' -NewStatus $l.Result -Note $l.Note
    }
    $script:RemoteList.Clear()
    if ($res.ConnectError) {
        Set-RemoteStatus ("Could not reach {0}: {1}{2}" -f $res.Computer, $res.ConnectError, (Get-RemoteHint $res.ConnectError)) '#F38BA8'
        return
    }
    # TeamViewer first, then the Print Spooler, so the list order is always the same
    $ordered = @($res.Rows | Where-Object { $_.Name } | Sort-Object @{ Expression = { if ($_.Name -like 'TeamViewer*') { 0 } else { 1 } } }, Display)
    foreach ($r in $ordered) {
        $script:RemoteList.Add([PSCustomObject]@{ Display = $r.Display; Name = $r.Name; Status = $r.Status; StartType = $r.StartType })
    }
    $failed = @($res.Log | Where-Object { $_.Result -eq 'Failed' })
    $when   = (Get-Date).ToString('HH:mm:ss')
    if ($failed.Count -gt 0) {
        $f = $failed[0]
        Set-RemoteStatus ("{0} action(s) failed on {1}. {2}: {3}{4}" -f $failed.Count, $res.Computer, $display[$f.Name], $f.Note, (Get-RemoteHint $f.Note)) '#F38BA8'
    } elseif ($job.Action -eq 'Query') {
        if ($script:RemoteList.Count -eq 0) { Set-RemoteStatus ("No TeamViewer or Print Spooler service found on {0} (checked at {1})." -f $res.Computer, $when) '#F9E2AF' }
        else { Set-RemoteStatus ("Loaded {0} service(s) from {1} at {2}." -f $script:RemoteList.Count, $res.Computer, $when) '#A6E3A1' }
    } else {
        Set-RemoteStatus ("{0} finished on {1} at {2}." -f $job.Action, $res.Computer, $when) '#A6E3A1'
    }
}
function Invoke-RemoteRowAction([string]$Action) {
    $row = $dgRemote.SelectedItem
    if (-not $row) { Set-RemoteStatus 'Select a service in the list first.' '#F9E2AF'; return }
    if ($row.IsProcess) { Set-RemoteStatus 'AnyDesk.exe is monitored as a process; service controls do not apply.' '#F9E2AF'; return }
    if ($Action -ne 'Start') {
        $ans = [System.Windows.MessageBox]::Show("$Action $($row.Display) on $($txtRemHost.Text.Trim())?`r`nAnyone using it on that PC will be interrupted.", 'Remote service', 'YesNo', 'Question')
        if ($ans -ne 'Yes') { return }
    }
    Start-RemoteJob $Action @([string]$row.Name)
}
$btnDevServices.Add_Click({
    $dev = $dgDevices.SelectedItem
    if ($dev) { $txtRemHost.Text = Get-RemoteHostFor $dev }
    $script:RemoteList.Clear()
    $pnlDiscover.Visibility = 'Collapsed'
    $pnlStationSnap.Visibility = 'Collapsed'
    $pnlRemote.Visibility = 'Visible'
    if ($txtRemHost.Text.Trim()) { Start-RemoteJob 'Query' @() }
    else { Set-RemoteStatus 'Type a computer name or IP, then click Load Services.' '#6C7086' }
})
$btnRemClose.Add_Click({ $pnlRemote.Visibility = 'Collapsed' })
$btnRemLoad.Add_Click({ Start-RemoteJob 'Query' @() })
$txtRemHost.Add_KeyDown({ if ($_.Key -eq 'Return') { Start-RemoteJob 'Query' @() } })
$btnRemStart.Add_Click({   Invoke-RemoteRowAction 'Start' })
$btnRemStop.Add_Click({    Invoke-RemoteRowAction 'Stop' })
$btnRemRestart.Add_Click({ Invoke-RemoteRowAction 'Restart' })
$btnRemStack.Add_Click({
    # Core + API services only (SQL is left alone), in start order, skipping Disabled / not installed
    $present = @{}
    foreach ($r in $script:RemoteList) { if ($r.StartType -ne 'Disabled') { $present[$r.Name] = $true } }
    $stack = @()
    foreach ($n in $script:StartOrder) {
        $d = $script:ServiceDefs | Where-Object { $_.Name -eq $n } | Select-Object -First 1
        if ($d -and $d.Group -in @('Core', 'API') -and $present.ContainsKey($n)) { $stack += $n }
    }
    if ($stack.Count -eq 0) { Set-RemoteStatus 'Load the services first - no EMBED Core/API services were found on this PC.' '#F9E2AF'; return }
    $list = ($stack | ForEach-Object { $nn = $_; ($script:ServiceDefs | Where-Object { $_.Name -eq $nn } | Select-Object -First 1).Display }) -join "`r`n  "
    $ans = [System.Windows.MessageBox]::Show("Restart the EMBED stack on $($txtRemHost.Text.Trim())?`r`n`r`n  $list`r`n`r`nStopped in reverse order, then started in order.", 'Restart EMBED Stack', 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }
    Start-RemoteJob 'Restart' $stack
})
# ------------------------------------------------------------
# FIXED REMOTE ADMIN TASKS (HTTP TrustedHosts or HTTPS; no arbitrary command entry)
# ------------------------------------------------------------
$dgAdminServices.ItemsSource = $script:RemoteAdminList
$script:RemoteAdminScript = {
    param([string]$computer, [System.Management.Automation.PSCredential]$credential, [string]$transport, [string]$task, [string]$serviceName)
    $session = $null
    try {
        $sessionOptions = New-PSSessionOption -OpenTimeout 15000 -OperationTimeout 30000
        $sessionParams = @{
            ComputerName = $computer
            Authentication = 'Negotiate'
            Credential = $credential
            SessionOption = $sessionOptions
            ErrorAction = 'Stop'
        }
        if ($transport -eq 'HTTPS') { $sessionParams.UseSSL = $true }
        $session = New-PSSession @sessionParams
        switch ($task) {
            'Check' {
                $data = Invoke-Command -Session $session -ErrorAction Stop -ScriptBlock {
                    $rdpDeny = (Get-ItemProperty -LiteralPath 'HKLM:\System\CurrentControlSet\Control\Terminal Server' -Name fDenyTSConnections -ErrorAction Stop).fDenyTSConnections
                    $rules = @(Get-NetFirewallRule -Name 'RemoteDesktop*' -ErrorAction SilentlyContinue)
                    [PSCustomObject]@{
                        Computer = $env:COMPUTERNAME
                        RdpEnabled = ([int]$rdpDeny -eq 0)
                        EnabledFirewallRules = @($rules | Where-Object { $_.Enabled -eq 'True' }).Count
                        FirewallRulesFound = $rules.Count
                    }
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Data = $data }
            }
            'EnableRdp' {
                $data = Invoke-Command -Session $session -ErrorAction Stop -ScriptBlock {
                    Set-ItemProperty -LiteralPath 'HKLM:\System\CurrentControlSet\Control\Terminal Server' -Name fDenyTSConnections -Value 0 -ErrorAction Stop | Out-Null
                    Set-ItemProperty -LiteralPath 'HKLM:\System\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp' -Name UserAuthentication -Value 1 -ErrorAction Stop | Out-Null
                    Enable-NetFirewallRule -DisplayGroup 'Remote Desktop' -ErrorAction Stop | Out-Null
                    [PSCustomObject]@{ Computer = $env:COMPUTERNAME; RdpEnabled = $true }
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Data = $data }
            }
            'LoadServices' {
                $rows = Invoke-Command -Session $session -ErrorAction Stop -ScriptBlock {
                    $services = @(Get-Service -ErrorAction Stop | Where-Object {
                        $_.Name -eq 'Spooler' -or $_.DisplayName -like '*Print Spooler*' -or
                        $_.Name -like 'TeamViewer*' -or $_.DisplayName -like '*TeamViewer*' -or
                        $_.Name -like 'AnyDesk*' -or $_.DisplayName -like '*AnyDesk*'
                    })
                    $results = @()
                    foreach ($service in $services) {
                        $results += [PSCustomObject]@{
                            Name = $service.Name; Display = $service.DisplayName; Status = $service.Status.ToString()
                            StartType = $service.StartType.ToString(); Detail = ''; IsProcess = $false
                        }
                    }
                    if (-not (@($services | Where-Object { $_.Name -eq 'Spooler' }).Count)) {
                        $results += [PSCustomObject]@{
                            Name = 'Spooler'; Display = 'Print Spooler'; Status = 'Not installed'
                            StartType = ''; Detail = 'Print Spooler service was not found.'; IsProcess = $false
                        }
                    }
                    $processes = @(Get-Process -Name AnyDesk -ErrorAction SilentlyContinue)
                    if ($processes.Count -gt 0) {
                        $pids = (@($processes | ForEach-Object { $_.Id }) -join ', ')
                        $results += [PSCustomObject]@{
                            Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Running'
                            StartType = 'Process'; Detail = "PID: $pids. Process-only check."; IsProcess = $true
                        }
                    } else {
                        $results += [PSCustomObject]@{
                            Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Not running'
                            StartType = 'Process'; Detail = 'Process-only check.'; IsProcess = $true
                        }
                    }
                    $results
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Rows = @($rows) }
            }
            { $_ -in 'StartService', 'RestartService' } {
                if ($serviceName -ne 'Spooler' -and $serviceName -notlike 'TeamViewer*' -and $serviceName -notlike 'AnyDesk*') {
                    throw "Service '$serviceName' is not in the allowed remote service list."
                }
                $data = Invoke-Command -Session $session -ArgumentList $task, $serviceName -ErrorAction Stop -ScriptBlock {
                    param($operation, $name)
                    $service = Get-Service -Name $name -ErrorAction Stop
                    if ($service.StartType -eq 'Disabled') { throw "Service '$name' is disabled." }
                    if ($operation -eq 'StartService') {
                        if ($service.Status -ne 'Running') {
                            Start-Service -Name $name -ErrorAction Stop
                            (Get-Service -Name $name -ErrorAction Stop).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
                        }
                    } else {
                        if ($service.Status -eq 'Running') {
                            Restart-Service -Name $name -Force -ErrorAction Stop
                        } else {
                            Start-Service -Name $name -ErrorAction Stop
                        }
                        (Get-Service -Name $name -ErrorAction Stop).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
                    }
                    [PSCustomObject]@{ Computer = $env:COMPUTERNAME; Name = $name; Status = (Get-Service -Name $name).Status.ToString() }
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Data = $data }
            }
            default { throw "Unsupported remote task '$task'." }
        }
    } catch {
        return [PSCustomObject]@{ Ok = $false; Task = $task; Error = $_.Exception.Message }
    } finally {
        if ($session) { Remove-PSSession -Session $session -ErrorAction SilentlyContinue }
    }
}
$script:RemoteAdminWmiScript = {
    param([string]$computer, [System.Management.Automation.PSCredential]$credential, [string]$task, [string]$serviceName)
    $scope = $null
    $defaultScope = $null
    $firewallScope = $null
    $registry = $null
    $password = $null
    try {
        Add-Type -AssemblyName System.Management
        $networkCredential = New-Object System.Net.NetworkCredential('', $credential.Password)
        $password = $networkCredential.Password
        $connectionOptions = New-Object System.Management.ConnectionOptions
        $connectionOptions.Username = $credential.UserName
        $connectionOptions.Password = $password
        $connectionOptions.Impersonation = [System.Management.ImpersonationLevel]::Impersonate
        $connectionOptions.Authentication = [System.Management.AuthenticationLevel]::PacketPrivacy
        $connectionOptions.EnablePrivileges = $true
        $connectionOptions.Timeout = [TimeSpan]::FromSeconds(15)

        $scope = New-Object System.Management.ManagementScope("\\$computer\root\cimv2", $connectionOptions)
        $scope.Connect()
        $defaultScope = New-Object System.Management.ManagementScope("\\$computer\root\default", $connectionOptions)
        $firewallScope = New-Object System.Management.ManagementScope("\\$computer\root\standardcimv2", $connectionOptions)
        $defaultScope.Connect()
        $firewallScope.Connect()

        $registryPath = 'System\CurrentControlSet\Control\Terminal Server'
        $regClass = New-Object System.Management.ManagementClass($defaultScope, (New-Object System.Management.ManagementPath('StdRegProv')), $null)
        $registry = $regClass
        $hklm = [uint32]2147483650
        $findFirewallRules = {
            $query = New-Object System.Management.ObjectQuery("SELECT * FROM MSFT_NetFirewallRule WHERE DisplayGroup = 'Remote Desktop'")
            $searcher = New-Object System.Management.ManagementObjectSearcher($firewallScope, $query)
            try { return @($searcher.Get()) } finally { $searcher.Dispose() }
        }
        switch ($task) {
            'Check' {
                $inputParams = $registry.GetMethodParameters('GetDWORDValue')
                $inputParams.hDefKey = $hklm
                $inputParams.sSubKeyName = $registryPath
                $inputParams.sValueName = 'fDenyTSConnections'
                $rdpResult = $registry.InvokeMethod('GetDWORDValue', $inputParams, $null)
                if ($rdpResult.ReturnValue -ne 0) { throw "Could not read the Remote Desktop registry value (WMI return $($rdpResult.ReturnValue))." }

                $rules = @(& $findFirewallRules)
                $enabledRules = @($rules | Where-Object { [int]$_.Enabled -eq 1 }).Count
                $data = [PSCustomObject]@{
                    Computer = $computer
                    RdpEnabled = ([int]$rdpResult.uValue -eq 0)
                    EnabledFirewallRules = $enabledRules
                    FirewallRulesFound = $rules.Count
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Data = $data }
            }
            'EnableWinRM' {
                $processClass = New-Object System.Management.ManagementClass(
                    $scope, (New-Object System.Management.ManagementPath('Win32_Process')), $null)
                $processResult = $null
                try {
                    $inputParams = $processClass.GetMethodParameters('Create')
                    $inputParams.CommandLine = 'cmd.exe /d /c winrm quickconfig -force'
                    $processResult = $processClass.InvokeMethod('Create', $inputParams, $null)
                    $processReturnValue = [int]$processResult.ReturnValue
                    $processId = [uint32]$processResult.ProcessId
                } finally {
                    if ($processResult) { $processResult.Dispose() }
                    $processClass.Dispose()
                }
                if ($processReturnValue -ne 0) {
                    throw "Could not start winrm quickconfig (WMI return $processReturnValue)."
                }

                $deadline = (Get-Date).AddSeconds(90)
                $processRunning = $true
                while ($processRunning -and (Get-Date) -lt $deadline) {
                    Start-Sleep -Milliseconds 500
                    $processQuery = New-Object System.Management.ObjectQuery(
                        "SELECT ProcessId FROM Win32_Process WHERE ProcessId = $processId")
                    $processSearcher = New-Object System.Management.ManagementObjectSearcher($scope, $processQuery)
                    $processes = @()
                    try {
                        $processes = @($processSearcher.Get())
                        $processRunning = ($processes.Count -gt 0)
                    } finally {
                        foreach ($process in $processes) { $process.Dispose() }
                        $processSearcher.Dispose()
                    }
                }
                if ($processRunning) {
                    throw 'Timed out waiting for winrm quickconfig to finish. The target may still be configuring WinRM; check it before retrying.'
                }

                $serviceQuery = New-Object System.Management.ObjectQuery(
                    "SELECT State, StartMode FROM Win32_Service WHERE Name = 'WinRM'")
                $serviceSearcher = New-Object System.Management.ManagementObjectSearcher($scope, $serviceQuery)
                $services = @()
                try {
                    $services = @($serviceSearcher.Get())
                    $winRmService = $services | Select-Object -First 1
                    if (-not $winRmService) { throw 'The target WinRM service was not found after quickconfig.' }
                    $serviceState = [string]$winRmService.State
                    $serviceStartMode = [string]$winRmService.StartMode
                } finally {
                    foreach ($service in $services) { $service.Dispose() }
                    $serviceSearcher.Dispose()
                }
                if ($serviceState -ne 'Running') {
                    throw "winrm quickconfig finished, but the WinRM service is $serviceState (startup: $serviceStartMode)."
                }

                $listenerPath = 'SOFTWARE\Microsoft\Windows\CurrentVersion\WSMAN\Listener'
                $listenerParams = $registry.GetMethodParameters('EnumKey')
                $listenerParams.hDefKey = $hklm
                $listenerParams.sSubKeyName = $listenerPath
                $listenerResult = $registry.InvokeMethod('EnumKey', $listenerParams, $null)
                if ($listenerResult.ReturnValue -ne 0) {
                    throw "winrm quickconfig finished, but the WinRM listener configuration could not be read (WMI return $($listenerResult.ReturnValue))."
                }
                $httpPort = ''
                foreach ($listenerName in @($listenerResult.sNames)) {
                    $valueParams = $registry.GetMethodParameters('GetStringValue')
                    $valueParams.hDefKey = $hklm
                    $valueParams.sSubKeyName = "$listenerPath\$listenerName"
                    $valueParams.sValueName = 'Transport'
                    $transportResult = $registry.InvokeMethod('GetStringValue', $valueParams, $null)
                    if ($transportResult.ReturnValue -ne 0) {
                        $transportResult.Dispose()
                        continue
                    }
                    $listenerTransport = [string]$transportResult.sValue
                    $transportResult.Dispose()
                    if ($listenerTransport -ne 'HTTP') { continue }
                    $portParams = $registry.GetMethodParameters('GetDWORDValue')
                    $portParams.hDefKey = $hklm
                    $portParams.sSubKeyName = "$listenerPath\$listenerName"
                    $portParams.sValueName = 'Port'
                    $portResult = $registry.InvokeMethod('GetDWORDValue', $portParams, $null)
                    if ($portResult.ReturnValue -eq 0) {
                        $httpPort = [string]$portResult.uValue
                    } else {
                        $portResult.Dispose()
                        $portParams = $registry.GetMethodParameters('GetStringValue')
                        $portParams.hDefKey = $hklm
                        $portParams.sSubKeyName = "$listenerPath\$listenerName"
                        $portParams.sValueName = 'Port'
                        $portResult = $registry.InvokeMethod('GetStringValue', $portParams, $null)
                        if ($portResult.ReturnValue -eq 0) { $httpPort = [string]$portResult.sValue }
                    }
                    $portResult.Dispose()
                    if ($httpPort) { break }
                }
                $listenerResult.Dispose()
                if (-not $httpPort) {
                    throw 'winrm quickconfig finished, but no HTTP WinRM listener was found.'
                }

                $firewallQuery = New-Object System.Management.ObjectQuery(
                    "SELECT Enabled FROM MSFT_NetFirewallRule WHERE Name LIKE 'WINRM-HTTP-In-TCP%'")
                $firewallSearcher = New-Object System.Management.ManagementObjectSearcher($firewallScope, $firewallQuery)
                $firewallRules = @()
                try {
                    $firewallRules = @($firewallSearcher.Get())
                    $enabledFirewallRules = @($firewallRules | Where-Object { [int]$_.Enabled -eq 1 }).Count
                } finally {
                    foreach ($firewallRule in $firewallRules) { $firewallRule.Dispose() }
                    $firewallSearcher.Dispose()
                }
                return [PSCustomObject]@{
                    Ok = $true; Task = $task
                    Data = [PSCustomObject]@{
                        Computer = $computer; ServiceStatus = $serviceState
                        ListenerPort = $httpPort; EnabledFirewallRules = $enabledFirewallRules
                    }
                }
            }
            'EnableRdp' {
                foreach ($entry in @(
                    @{ Path = $registryPath; Name = 'fDenyTSConnections'; Value = [uint32]0 },
                    @{ Path = ($registryPath + '\WinStations\RDP-Tcp'); Name = 'UserAuthentication'; Value = [uint32]1 }
                )) {
                    $inputParams = $registry.GetMethodParameters('SetDWORDValue')
                    $inputParams.hDefKey = $hklm
                    $inputParams.sSubKeyName = $entry.Path
                    $inputParams.sValueName = $entry.Name
                    $inputParams.uValue = $entry.Value
                    $setResult = $registry.InvokeMethod('SetDWORDValue', $inputParams, $null)
                    if ($setResult.ReturnValue -ne 0) { throw "Could not set $($entry.Name) (WMI return $($setResult.ReturnValue))." }
                }
                $rules = @(& $findFirewallRules)
                if ($rules.Count -eq 0) { throw 'No Remote Desktop firewall rules were found in root\standardcimv2.' }
                foreach ($rule in $rules) {
                    if ([int]$rule.Enabled -ne 1) {
                        $rule['Enabled'] = [uint16]1
                        $null = $rule.Put()
                    }
                    $rule.Dispose()
                }
                return [PSCustomObject]@{
                    Ok = $true; Task = $task
                    Data = [PSCustomObject]@{ Computer = $computer; RdpEnabled = $true; FirewallRulesEnabled = $rules.Count }
                }
            }
            'LoadServices' {
                $query = New-Object System.Management.ObjectQuery('SELECT Name, DisplayName, State, StartMode FROM Win32_Service')
                $searcher = New-Object System.Management.ManagementObjectSearcher($scope, $query)
                try { $services = @($searcher.Get()) } finally { $searcher.Dispose() }
                $rows = @()
                $hasSpooler = $false
                foreach ($service in $services) {
                    $matches = ($service.Name -eq 'Spooler' -or $service.DisplayName -like '*Print Spooler*' -or
                        $service.Name -like 'TeamViewer*' -or $service.DisplayName -like '*TeamViewer*' -or
                        $service.Name -like 'AnyDesk*' -or $service.DisplayName -like '*AnyDesk*')
                    if ($matches) {
                        if ($service.Name -eq 'Spooler') { $hasSpooler = $true }
                        $status = [string]$service.State
                        if ($status -eq 'Running') { $status = 'Running' }
                        elseif ($status -eq 'Stopped') { $status = 'Stopped' }
                        $rows += [PSCustomObject]@{
                            Name = [string]$service.Name; Display = [string]$service.DisplayName
                            Status = $status; StartType = [string]$service.StartMode; Detail = ''; IsProcess = $false
                        }
                    }
                    $service.Dispose()
                }
                if (-not $hasSpooler) {
                    $rows += [PSCustomObject]@{
                        Name = 'Spooler'; Display = 'Print Spooler'; Status = 'Not installed'
                        StartType = ''; Detail = 'Print Spooler service was not found.'; IsProcess = $false
                    }
                }
                $processQuery = New-Object System.Management.ObjectQuery("SELECT ProcessId FROM Win32_Process WHERE Name = 'AnyDesk.exe'")
                $processSearcher = New-Object System.Management.ManagementObjectSearcher($scope, $processQuery)
                try { $processes = @($processSearcher.Get()) } finally { $processSearcher.Dispose() }
                if ($processes.Count -gt 0) {
                    $pids = (@($processes | ForEach-Object { $_.ProcessId }) -join ', ')
                    $rows += [PSCustomObject]@{
                        Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Running'
                        StartType = 'Process'; Detail = "PID: $pids. Process-only check."; IsProcess = $true
                    }
                    foreach ($process in $processes) { $process.Dispose() }
                } else {
                    $rows += [PSCustomObject]@{
                        Name = 'AnyDesk.exe'; Display = 'AnyDesk process'; Status = 'Not running'
                        StartType = 'Process'; Detail = 'Process-only check.'; IsProcess = $true
                    }
                }
                return [PSCustomObject]@{ Ok = $true; Task = $task; Rows = $rows }
            }
            { $_ -in 'StartService', 'RestartService' } {
                if ($serviceName -ne 'Spooler' -and $serviceName -notlike 'TeamViewer*' -and $serviceName -notlike 'AnyDesk*') {
                    throw "Service '$serviceName' is not in the allowed remote service list."
                }
                $escapedName = $serviceName.Replace('\', '\\').Replace("'", "\'")
                $query = New-Object System.Management.ObjectQuery("SELECT * FROM Win32_Service WHERE Name = '$escapedName'")
                $searcher = New-Object System.Management.ManagementObjectSearcher($scope, $query)
                try { $service = @($searcher.Get()) | Select-Object -First 1 } finally { $searcher.Dispose() }
                if (-not $service) { throw "Service '$serviceName' was not found." }
                if ([string]$service.StartMode -eq 'Disabled') { throw "Service '$serviceName' is disabled." }
                if ($task -eq 'RestartService' -and [string]$service.State -eq 'Running') {
                    $stopResult = $service.InvokeMethod('StopService', $null, $null)
                    if ($stopResult.ReturnValue -ne 0) { throw "Could not stop '$serviceName' (WMI return $($stopResult.ReturnValue))." }
                    $deadline = (Get-Date).AddSeconds(30)
                    do {
                        Start-Sleep -Milliseconds 500
                        $service.Get()
                    } while ([string]$service.State -ne 'Stopped' -and (Get-Date) -lt $deadline)
                    if ([string]$service.State -ne 'Stopped') { throw "Timed out waiting for '$serviceName' to stop." }
                }
                if ([string]$service.State -ne 'Running') {
                    $startResult = $service.InvokeMethod('StartService', $null, $null)
                    if ($startResult.ReturnValue -ne 0) { throw "Could not start '$serviceName' (WMI return $($startResult.ReturnValue))." }
                }
                $deadline = (Get-Date).AddSeconds(30)
                do {
                    Start-Sleep -Milliseconds 500
                    $service.Get()
                } while ([string]$service.State -ne 'Running' -and (Get-Date) -lt $deadline)
                if ([string]$service.State -ne 'Running') { throw "Timed out waiting for '$serviceName' to run." }
                $data = [PSCustomObject]@{ Computer = $computer; Name = $serviceName; Status = [string]$service.State }
                $service.Dispose()
                return [PSCustomObject]@{ Ok = $true; Task = $task; Data = $data }
            }
            default { throw "Unsupported remote task '$task'." }
        }
    } catch {
        return [PSCustomObject]@{ Ok = $false; Task = $task; Error = $_.Exception.Message }
    } finally {
        if ($registry) { $registry.Dispose() }
        if ($scope) { $scope.Dispose() }
        if ($defaultScope) { $defaultScope.Dispose() }
        if ($firewallScope) { $firewallScope.Dispose() }
        $password = $null
    }
}
function Set-RemoteAdminStatus([string]$text, [string]$hex) {
    $txtAdminStatus.Text = $text
    $txtAdminStatus.Foreground = ColorBrush $hex
}
function Set-RemoteAdminButtons([bool]$enabled) {
    foreach ($button in @($btnAdminCheck, $btnAdminEnableRdp, $btnAdminEnableWinRm, $btnAdminLoadServices, $btnAdminStartService, $btnAdminRestartService)) {
        $button.IsEnabled = $enabled
    }
}
function Start-RemoteAdminTask([string]$Task, [string]$ServiceName) {
    $computer = $txtAdminHost.Text.Trim()
    $transport = switch ($cmbAdminTransport.SelectedIndex) {
        1 { 'HTTPS' }
        2 { 'WMI/DCOM' }
        default { 'HTTP' }
    }
    if (-not $computer -or $computer -notmatch '^[A-Za-z0-9._-]+$') {
        Set-RemoteAdminStatus 'Enter a valid computer hostname or IP.' '#F38BA8'
        return
    }
    if ($script:RemoteAdminJob) { Set-RemoteAdminStatus 'A remote admin task is already running.' '#F9E2AF'; return }
    if ($Task -eq 'EnableWinRM' -and $transport -ne 'WMI/DCOM') {
        Set-RemoteAdminStatus 'Select WMI / DCOM to enable WinRM; this action cannot bootstrap through WinRM.' '#F9E2AF'
        return
    }
    if ($transport -eq 'HTTP') {
        try {
            $trustedHosts = [string](Get-Item -LiteralPath WSMan:\localhost\Client\TrustedHosts -ErrorAction Stop).Value
            $trustedEntries = @($trustedHosts -split ',' | ForEach-Object { $_.Trim() })
            if ($computer -notin $trustedEntries) {
                Set-RemoteAdminStatus "HTTP WinRM blocked: '$computer' is not an exact TrustedHosts entry on this PC. Add only the intended target IP/name to TrustedHosts, then retry." '#F38BA8'
                return
            }
        } catch {
            Set-RemoteAdminStatus "Could not read this PC's WinRM TrustedHosts configuration: $($_.Exception.Message)" '#F38BA8'
            return
        }
    }
    $device = $dgDevices.SelectedItem
    $credentialHost = [string]$computer
    if ($device -and $device.Name -and
        ($computer -ieq [string]$device.Name -or $computer -in @([string]$device.CurrentIP, [string]$device.LastKnownIP))) {
        $credentialHost = ([string]$device.Name -split '\.')[0]
    }
    $credentialUser = 'emb-ecs'
    if ($credentialHost -and $credentialHost -notmatch '^[0-9.]+$' -and $credentialHost -notmatch '^[0-9A-Fa-f:]+$') {
        $credentialUser = "$credentialHost\emb-ecs"
    } elseif ($device -and $device.Name) {
        $resolvedHost = ([string]$device.Name -split '\.')[0]
        if ($resolvedHost) { $credentialUser = "$resolvedHost\emb-ecs" }
    }
    $credential = $null
    $rs = $null
    $ps = $null
    try {
        $credential = Get-Credential -UserName $credentialUser -Message "Enter an administrator account for $computer ($transport)."
        if (-not $credential) { Set-RemoteAdminStatus 'Cancelled; no remote task was run.' '#6C7086'; return }
        $rs = [runspacefactory]::CreateRunspace()
        $rs.Open()
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        $workerScript = $script:RemoteAdminScript
        if ($transport -eq 'WMI/DCOM') { $workerScript = $script:RemoteAdminWmiScript }
        if ($transport -eq 'WMI/DCOM') {
            [void]$ps.AddScript($workerScript.ToString()).AddArgument($computer).AddArgument($credential).AddArgument($Task).AddArgument($ServiceName)
        } else {
            [void]$ps.AddScript($workerScript.ToString()).AddArgument($computer).AddArgument($credential).AddArgument($transport).AddArgument($Task).AddArgument($ServiceName)
        }
        $script:RemoteAdminJob = @{
            PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Task = $Task
            Computer = $computer; Credential = $credential; Transport = $transport
        }
        if ($Task -eq 'LoadServices') {
            $script:RemoteAdminList.Clear()
            $script:RemoteAdminListHost = ''
            $script:RemoteAdminListTransport = ''
        }
        Set-RemoteAdminButtons $false
        $taskLabel = @{
            Check = "Checking $transport, RDP, and firewall status"
            EnableRdp = 'Enabling RDP'
            EnableWinRM = 'Configuring WinRM through WMI/DCOM'
            LoadServices = 'Checking services'
            StartService = "Starting $ServiceName"
            RestartService = "Restarting $ServiceName"
        }[$Task]
        Set-RemoteAdminStatus "$taskLabel on $computer..." '#89B4FA'
    } catch {
        if ($credential -and $credential.Password) { $credential.Password.Dispose() }
        if ($ps) { $ps.Dispose() }
        if ($rs) { if ($rs.RunspaceStateInfo.State -eq 'Opened') { $rs.Close() }; $rs.Dispose() }
        Set-RemoteAdminButtons $true
        Set-RemoteAdminStatus "Could not start remote task: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-RemoteAdminTask {
    $job = $script:RemoteAdminJob
    $script:RemoteAdminJob = $null
    Set-RemoteAdminButtons $true
    $result = $null
    try {
        $result = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1
    } catch {
        Set-RemoteAdminStatus "Remote task failed: $($_.Exception.Message)" '#F38BA8'
        return
    } finally {
        try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {}
        if ($job.Credential -and $job.Credential.Password) { $job.Credential.Password.Dispose() }
    }
    if (-not $result) { Set-RemoteAdminStatus 'The remote task returned no result.' '#F38BA8'; return }
    if (-not $result.Ok) {
        $setupHint = 'Confirm WinRM is enabled on the target and that the account is an administrator.'
        if ($job.Transport -eq 'HTTP') {
            $setupHint = 'Confirm the target has the default HTTP WinRM listener, this exact target is in TrustedHosts, and the account is an administrator.'
        } elseif ($job.Transport -eq 'HTTPS') {
            $setupHint = 'Confirm the target has an HTTPS WinRM listener, a trusted certificate matching the hostname, and an administrator account.'
        } else {
            $setupHint = 'Confirm TCP 135 and the dynamic RPC port range are allowed through the target firewall, WMI/DCOM remote access is enabled, and the account is an administrator.'
        }
        Set-RemoteAdminStatus ("{0} remote task failed on {1}: {2} {3}" -f $job.Transport, $job.Computer, $result.Error, $setupHint) '#F38BA8'
        return
    }
    switch ($job.Task) {
        'Check' {
            $rdp = 'Disabled'; if ($result.Data.RdpEnabled) { $rdp = 'Enabled' }
            $firewall = "$($result.Data.EnabledFirewallRules) enabled of $($result.Data.FirewallRulesFound) RDP firewall rules"
            if ($result.Data.FirewallRulesFound -eq 0) { $firewall = 'No matching RDP firewall rules found' }
            Set-RemoteAdminStatus ("{0} connected to {1}. RDP: {2}; {3}." -f $job.Transport, $result.Data.Computer, $rdp, $firewall) '#A6E3A1'
        }
        'EnableRdp' {
            Set-RemoteAdminStatus ("RDP and the Remote Desktop firewall group were enabled on {0}. Test the RDP connection." -f $result.Data.Computer) '#A6E3A1'
        }
        'EnableWinRM' {
            $message = "WinRM HTTP is enabled on {0} (listener port {1}; service {2})." -f $result.Data.Computer, $result.Data.ListenerPort, $result.Data.ServiceStatus
            if ($result.Data.EnabledFirewallRules -gt 0) {
                $message += " $($result.Data.EnabledFirewallRules) matching inbound firewall rule(s) are enabled."
                Set-RemoteAdminStatus $message '#A6E3A1'
            } else {
                $message += ' No enabled WinRM HTTP firewall rule was found; check the target firewall or Group Policy.'
                Set-RemoteAdminStatus $message '#F9E2AF'
            }
        }
        'LoadServices' {
            $script:RemoteAdminList.Clear()
            foreach ($row in @($result.Rows)) { $script:RemoteAdminList.Add($row) }
            $script:RemoteAdminListHost = [string]$job.Computer
            $script:RemoteAdminListTransport = [string]$job.Transport
            Set-RemoteAdminStatus ("Loaded {0} service/process checks from {1}. AnyDesk.exe is check-only." -f $script:RemoteAdminList.Count, $job.Computer) '#A6E3A1'
        }
        { $_ -in 'StartService', 'RestartService' } {
            Set-RemoteAdminStatus ("{0} is {1} on {2}." -f $result.Data.Name, $result.Data.Status, $job.Computer) '#A6E3A1'
        }
    }
}
function Invoke-RemoteAdminServiceAction([string]$Task) {
    $row = $dgAdminServices.SelectedItem
    if (-not $row) { Set-RemoteAdminStatus 'Select a service first.' '#F9E2AF'; return }
    $transport = switch ($cmbAdminTransport.SelectedIndex) {
        1 { 'HTTPS' }
        2 { 'WMI/DCOM' }
        default { 'HTTP' }
    }
    if ($script:RemoteAdminListHost -ne $txtAdminHost.Text.Trim() -or $script:RemoteAdminListTransport -ne $transport) {
        Set-RemoteAdminStatus 'Reload the service list for the current computer and transport before running a service action.' '#F9E2AF'
        return
    }
    if ($row.IsProcess) { Set-RemoteAdminStatus 'AnyDesk.exe is a process check and cannot be started or restarted as a service.' '#F9E2AF'; return }
    if ($row.Name -ne 'Spooler' -and $row.Name -notlike 'TeamViewer*' -and $row.Name -notlike 'AnyDesk*') {
        Set-RemoteAdminStatus 'That service is not in the allowed remote service list.' '#F38BA8'
        return
    }
    $action = 'Start'; if ($Task -eq 'RestartService') { $action = 'Restart' }
    $answer = [System.Windows.MessageBox]::Show("$action $($row.Display) on $($txtAdminHost.Text.Trim())?", 'Confirm remote service action', 'YesNo', 'Warning')
    if ($answer -ne 'Yes') { return }
    Start-RemoteAdminTask $Task ([string]$row.Name)
}
$btnDevRemoteAdmin.Add_Click({
    $device = $dgDevices.SelectedItem
    if (-not $device) { $txtDevStatus.Text = 'Select a device first.'; return }
    $txtAdminHost.Text = Get-DeviceTarget $device
    $script:RemoteAdminList.Clear()
    $script:RemoteAdminListHost = ''
    $script:RemoteAdminListTransport = ''
    $pnlRemote.Visibility = 'Collapsed'
    $pnlDiscover.Visibility = 'Collapsed'
    $pnlRemoteAdmin.Visibility = 'Visible'
    Set-RemoteAdminStatus 'HTTP requires an exact TrustedHosts entry; HTTPS requires a trusted matching certificate; WMI/DCOM requires TCP 135 and dynamic RPC access. Test readiness first.' '#6C7086'
})
$btnAdminCheck.Add_Click({ Start-RemoteAdminTask 'Check' '' })
$btnAdminEnableRdp.Add_Click({
    $answer = [System.Windows.MessageBox]::Show(
        "Enable Remote Desktop and its firewall rules on $($txtAdminHost.Text.Trim())?`r`nThis changes the remote computer's registry and firewall configuration.",
        'Confirm enabling Remote Desktop', 'YesNo', 'Warning')
    if ($answer -eq 'Yes') { Start-RemoteAdminTask 'EnableRdp' '' }
})
$btnAdminEnableWinRm.Add_Click({
    if ($cmbAdminTransport.SelectedIndex -ne 2) {
        Set-RemoteAdminStatus 'Select WMI / DCOM before enabling WinRM; this action cannot bootstrap through WinRM.' '#F9E2AF'
        return
    }
    $answer = [System.Windows.MessageBox]::Show(
        "Run the fixed 'winrm quickconfig -force' setup on $($txtAdminHost.Text.Trim()) through WMI/DCOM?`r`n`r`nThis enables the WinRM service, creates an HTTP listener (normally port 5985), and configures the target firewall. Review the target's firewall policy afterward.",
        'Confirm enabling WinRM',
        'YesNo',
        'Warning')
    if ($answer -eq 'Yes') { Start-RemoteAdminTask 'EnableWinRM' '' }
})
$btnAdminLoadServices.Add_Click({ Start-RemoteAdminTask 'LoadServices' '' })
$btnAdminStartService.Add_Click({ Invoke-RemoteAdminServiceAction 'StartService' })
$btnAdminRestartService.Add_Click({ Invoke-RemoteAdminServiceAction 'RestartService' })
$btnAdminClose.Add_Click({ $pnlRemoteAdmin.Visibility = 'Collapsed' })
# ------------------------------------------------------------
# DATABASE VERSION (header badge)
# Reads Property_Id 22608 / 22609 / 22610 (Database Version / Full / Informational) from the EMBED properties table.
# The table is found automatically: any table in a user database with Property_Id, Descriptor and Value columns.
# ------------------------------------------------------------
$script:DbVerScript = {
    param($sqlServer)
    $out = [ordered]@{ Ok = $false; Error = ''; Database = ''; Table = ''; Version = ''; Full = ''; Info = ''; Others = '' }
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function New-Conn([string]$db) {
        $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
        $b['Data Source']              = $sqlServer
        $b['Initial Catalog']          = $db
        $b['Integrated Security']      = $true
        $b['TrustServerCertificate']   = $true
        $b['Connect Timeout']          = 5
        $b['Application Name']         = 'EMBED Services Dashboard'
        New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
    }
    try {
        $dbs = @()
        $cn = New-Conn 'master'
        try {
            $cn.Open()
            $cmd = $cn.CreateCommand(); $cmd.CommandTimeout = 10
            $cmd.CommandText = 'SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0 ORDER BY name'
            $rd = $cmd.ExecuteReader()
            while ($rd.Read()) { $dbs += $rd.GetString(0) }
            $rd.Close()
        } finally { $cn.Dispose() }

        $hits = @()
        foreach ($db in $dbs) {
            $c = New-Conn $db
            try {
                $c.Open()
                $cmd = $c.CreateCommand(); $cmd.CommandTimeout = 10
                $cmd.CommandText = @"
SELECT TOP 1 QUOTENAME(SCHEMA_NAME(t.schema_id)) + '.' + QUOTENAME(t.name)
FROM sys.tables t
WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Property_Id')
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Descriptor')
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Value')
"@
                $tbl = $cmd.ExecuteScalar()
                if (-not $tbl -or $tbl -is [DBNull]) { continue }
                $cmd.CommandText = "SELECT Property_Id, CAST(Descriptor AS nvarchar(400)), CAST(Value AS nvarchar(400)) FROM $tbl " +
                                   "WHERE Property_Id IN (22608, 22609, 22610) OR Descriptor IN ('Database Version', 'Database Full Version', 'Database Informational Version')"
                $h = @{ Database = $db; Table = [string]$tbl; Version = ''; Full = ''; Info = '' }
                $rd = $cmd.ExecuteReader()
                while ($rd.Read()) {
                    $id   = [string]$rd.GetValue(0)
                    $desc = if ($rd.IsDBNull(1)) { '' } else { $rd.GetString(1).Trim() }
                    $val  = if ($rd.IsDBNull(2)) { '' } else { $rd.GetString(2).Trim() }
                    if     ($id -eq '22608' -or $desc -eq 'Database Version')               { $h.Version = $val }
                    elseif ($id -eq '22609' -or $desc -eq 'Database Full Version')          { $h.Full    = $val }
                    elseif ($id -eq '22610' -or $desc -eq 'Database Informational Version') { $h.Info    = $val }
                }
                $rd.Close()
                if ($h.Version -or $h.Full -or $h.Info) { $hits += $h }
            } catch {
                # no access to this database or not an EMBED database - skip it
            } finally { $c.Dispose() }
        }
        if ($hits.Count -gt 0) {
            $f = $hits[0]
            $out.Database = $f.Database; $out.Table = $f.Table
            $out.Version  = $f.Version;  $out.Full  = $f.Full; $out.Info = $f.Info
            if ($hits.Count -gt 1) {
                $out.Others = (@($hits | Select-Object -Skip 1 | ForEach-Object { "$($_.Database) = $($_.Full)$(if (-not $_.Full) { $_.Version })" }) -join ', ')
            }
        }
        $out.Ok = $true
    } catch {
        $out.Error = Get-Deepest $_
    }
    [PSCustomObject]$out
}
function Start-DbVersionCheck {
    if ($script:DbVerJob) { return }
    $script:LastDbVerCheck = Get-Date
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:DbVerScript.ToString()).AddArgument([string]$script:GuruSqlServer)
        $script:DbVerJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
    } catch {
        $script:DbVerJob = $null
    }
}
function Get-DbVersionText {
    $r = $script:DbVer
    if (-not $r)    { return 'Database version: not checked yet' }
    if (-not $r.Ok) { return "Database version: could not connect to $($script:GuruSqlServer) - $($r.Error)" }
    if (-not ($r.Version -or $r.Full -or $r.Info)) { return "Database version: not found on $($script:GuruSqlServer)" }
    $lines = @(
        "Database Version:               $($r.Version)",
        "Database Full Version:          $($r.Full)",
        "Database Informational Version: $($r.Info)",
        "Database:                       $($r.Database) on $($script:GuruSqlServer)"
    )
    if ($r.Others) { $lines += "Other EMBED databases:          $($r.Others)" }
    return ($lines -join "`r`n")
}
function Complete-DbVersionCheck {
    $job = $script:DbVerJob
    $script:DbVerJob = $null
    $res = $null
    try     { $res = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $res = [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message; Version = ''; Full = ''; Info = '' } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $res) { return }
    $prev = $script:DbVer
    $script:DbVer = $res
    if (-not $res.Ok) {
        $txtDbVer.Text         = 'No SQL connection'
        $txtDbVer.Foreground   = ColorBrush '#F38BA8'
        $dbBadge.Background    = ColorBrush '#30F38BA8'
    } elseif (-not ($res.Version -or $res.Full -or $res.Info)) {
        $txtDbVer.Text         = 'Not found'
        $txtDbVer.Foreground   = ColorBrush '#F9E2AF'
        $dbBadge.Background    = ColorBrush '#30F9E2AF'
    } else {
        $shown = $res.Full; if (-not $shown) { $shown = $res.Version }; if (-not $shown) { $shown = $res.Info }
        $txtDbVer.Text         = $shown
        $txtDbVer.Foreground   = ColorBrush '#CBA6F7'
        $dbBadge.Background    = ColorBrush '#30CBA6F7'
    }
    $dbBadge.ToolTip = (Get-DbVersionText) + "`r`n`r`nClick to copy"
    # Log upgrades / changes to History
    if ($prev -and $prev.Ok -and $res.Ok -and $prev.Full -and $res.Full -and $prev.Full -ne $res.Full) {
        Add-HistoryEntry -ServiceName "Database $($res.Database)" -Group 'SQL' -OldStatus $prev.Full -NewStatus $res.Full -Note 'Database version changed'
    }
}
$dbBadge.Add_MouseLeftButtonUp({
    try { [System.Windows.Clipboard]::SetText((Get-DbVersionText)); $statusBar.Text = 'Database version copied to clipboard.' }
    catch { $statusBar.Text = "Copy failed: $($_.Exception.Message)" }
})
# ------------------------------------------------------------
# SOFTWARE (place installers on a station and optionally run them)
# ------------------------------------------------------------
$dgPackages.ItemsSource = $script:Packages
# Background job: copy the installer (or its whole folder) to \\PC\C$\<station folder>\<package>, verify it,
# then optionally start it on the station through WMI and wait for the exit code.
$script:SoftwareScript = {
    param($computer, $pkgName, $installer, $wholeFolder, $instArgs, $stationRoot, $doInstall, $q, $timeoutMin)
    function Log([string]$m) { $q.Enqueue(('{0}  {1}' -f (Get-Date).ToString('HH:mm:ss'), $m)) }
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    $action = 'Copy'; if ($doInstall) { $action = 'Install' }
    $res = [ordered]@{ Ok = $false; Computer = $computer; Package = $pkgName; Action = $action; Message = ''; ExitCode = $null }
    try {
        Log "==== $action '$pkgName' -> $computer ===="
        $ok = $false
        $tc = New-Object System.Net.Sockets.TcpClient
        try { $t = $tc.ConnectAsync($computer, 445); $ok = ($t.Wait(3000) -and $tc.Connected) } catch {} finally { $tc.Close() }
        if (-not $ok) { throw "$computer is not answering on port 445 (file sharing). It may be off, the name may be wrong, or its firewall blocks it." }
        if (-not (Test-Path -LiteralPath $installer)) { throw "Installer not found on this server: $installer" }
        $file      = Split-Path $installer -Leaf
        $srcDir    = Split-Path $installer -Parent
        $destLocal = Join-Path $stationRoot $pkgName
        $destUnc   = '\\' + $computer + '\' + $destLocal.Substring(0, 1) + '$' + $destLocal.Substring(2)
        Log "Station folder: $destLocal"
        if (Test-Path -LiteralPath $destUnc) { Log 'Removing the previous copy...'; Remove-Item -LiteralPath $destUnc -Recurse -Force }
        New-Item -ItemType Directory -Path $destUnc -Force | Out-Null
        if ($wholeFolder) {
            $size = (Get-ChildItem -LiteralPath $srcDir -Recurse -File | Measure-Object Length -Sum).Sum
            Log ('Copying folder {0} ({1:N1} MB)...' -f $srcDir, ($size / 1MB))
            $rcArgs = @($srcDir, $destUnc, '/E')
        } else {
            Log ('Copying {0} ({1:N1} MB)...' -f $file, ((Get-Item -LiteralPath $installer).Length / 1MB))
            $rcArgs = @($srcDir, $destUnc, $file)
        }
        $rcOut  = & robocopy.exe @rcArgs /R:2 /W:3 /NP /NFL /NDL /NJH 2>&1
        $rcCode = $LASTEXITCODE
        foreach ($l in @($rcOut)) { $s = "$l".Trim(); if ($s -match '^(Dirs|Files|Bytes|Times|Speed)\s*:') { Log "  $s" } }
        if ($rcCode -ge 8) { throw "Copy failed (robocopy code $rcCode)." }
        $dst = Join-Path $destUnc $file
        if (-not (Test-Path -LiteralPath $dst)) { throw 'The installer is missing on the station after the copy.' }
        if ((Get-Item -LiteralPath $dst).Length -ne (Get-Item -LiteralPath $installer).Length) { throw 'The installer on the station does not match the server copy (size differs).' }
        Log 'Copy verified.'
        if (-not $doInstall) {
            $res.Ok = $true; $res.Message = "Copied to $destLocal"
            Log 'Done.'
            return [PSCustomObject]$res
        }
        $instLocal = Join-Path $destLocal $file
        $exitLocal = Join-Path $destLocal '_exitcode.txt'
        $exitUnc   = Join-Path $destUnc '_exitcode.txt'
        if ($file -like '*.msi') {
            $a = $instArgs; if (-not $a) { $a = '/qn /norestart' }
            $inner = "msiexec.exe /i `"$instLocal`" $a /l*v `"$(Join-Path $destLocal '_install.log')`""
        } else {
            $inner = ("`"$instLocal`" $instArgs").Trim()
        }
        # cmd records the installer's exit code in a file so we can read it back over the share
        $cmdLine = 'cmd.exe /v:on /c "' + $inner + ' & echo !errorlevel!>"' + $exitLocal + '""'
        Log "Running on station: $inner"
        $cs = New-CimSession -ComputerName $computer -SessionOption (New-CimSessionOption -Protocol Dcom) -OperationTimeoutSec 30 -ErrorAction Stop
        try {
            $r = Invoke-CimMethod -CimSession $cs -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine; CurrentDirectory = $destLocal } -ErrorAction Stop
            if ($r.ReturnValue -ne 0) { throw "Windows refused to start the installer (Win32_Process code $($r.ReturnValue))." }
            $procId = $r.ProcessId
            Log "Installer started (PID $procId). Waiting for it to finish (max $timeoutMin min)..."
            $start = Get-Date; $deadline = $start.AddMinutes($timeoutMin); $gone = $null; $lastNote = $start
            while ($true) {
                Start-Sleep -Seconds 5
                if (Test-Path -LiteralPath $exitUnc) { break }
                $p = Get-CimInstance -CimSession $cs -ClassName Win32_Process -Filter "ProcessId=$procId" -ErrorAction SilentlyContinue
                if (-not $p) {
                    if (-not $gone) { $gone = Get-Date } elseif (((Get-Date) - $gone).TotalSeconds -gt 15) { break }
                }
                if ((Get-Date) -gt $deadline) { throw "The installer is still running after $timeoutMin minutes (PID $procId on $computer). It is probably waiting for input - the install arguments must make it silent." }
                if (((Get-Date) - $lastNote).TotalSeconds -ge 60) { $lastNote = Get-Date; Log ('Still installing... {0:N0} min' -f ((Get-Date) - $start).TotalMinutes) }
            }
        } finally { Remove-CimSession $cs -ErrorAction SilentlyContinue }
        if (-not (Test-Path -LiteralPath $exitUnc)) { throw 'The installer ended but no exit code was recorded.' }
        $ec = 0
        if (-not [int]::TryParse(([string](Get-Content -LiteralPath $exitUnc -Raw)).Trim(), [ref]$ec)) { throw 'Could not read the installer exit code.' }
        $res.ExitCode = $ec
        switch ($ec) {
            0       { $res.Ok = $true; $res.Message = 'Installed successfully' }
            3010    { $res.Ok = $true; $res.Message = 'Installed - restart the station to finish' }
            1641    { $res.Ok = $true; $res.Message = 'Installed - the installer is restarting the station' }
            1618    { $res.Message = 'Another installation is already running on the station - try again in a few minutes (1618)' }
            1603    { $res.Message = "Install failed (1603 fatal error). See $destLocal on the station for logs" }
            1602    { $res.Message = 'Install was cancelled (1602)' }
            default { $res.Message = "Installer exited with code $ec" }
        }
        Log "Exit code $ec - $($res.Message)"
    } catch {
        $m = Get-Deepest $_
        if ($m -match 'Access is denied|Access to the path') { $m += ' - your account must be an administrator on the station.' }
        if ($m -match 'RPC server is unavailable')            { $m += ' - the station firewall blocks remote management (WMI).' }
        $res.Message = $m
        Log "ERROR: $m"
    }
    [PSCustomObject]$res
}
function Set-SwStatus([string]$text, [string]$hex) { $txtSwStatus.Text = $text; $txtSwStatus.Foreground = ColorBrush $hex }
function Set-SwButtons([bool]$on) { foreach ($b in @($btnSwCopy, $btnSwInstall, $btnSwRemove)) { $b.IsEnabled = $on } }
function Get-SwStation {
    $c = $txtSwStation.Text.Trim()
    if (-not $c) { Set-SwStatus 'Enter the station name or IP first.' '#F38BA8'; return $null }
    if ($c -notmatch '^[A-Za-z0-9._-]+$') { Set-SwStatus 'Station: use letters, numbers, dots, dashes or underscores only.' '#F38BA8'; return $null }
    return $c
}
function Start-SoftwareJob([bool]$Install) {
    if ($script:SwJob) { Set-SwStatus 'Still working on the last request...' '#89B4FA'; return }
    $pkg = $dgPackages.SelectedItem
    if (-not $pkg) { Set-SwStatus 'Select a package in the list first.' '#F9E2AF'; return }
    $pc = Get-SwStation; if (-not $pc) { return }
    if ($Install) {
        $ans = [System.Windows.MessageBox]::Show("Install '$($pkg.Name)' on $pc now?`r`n`r`nClose the application on that station first. The installer runs silently with:`r`n$($pkg.Installer) $($pkg.Args)", 'Copy + Install', 'YesNo', 'Question')
        if ($ans -ne 'Yes') { return }
    }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:SoftwareScript.ToString()).AddArgument($pc).AddArgument([string]$pkg.Name).AddArgument([string]$pkg.Installer).AddArgument([bool]$pkg.WholeFolder).AddArgument([string]$pkg.Args).AddArgument([string]$script:SoftwareConfig['StationRoot']).AddArgument($Install).AddArgument($script:SwLog).AddArgument([int]$script:SwTimeoutMin)
        $script:SwJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Pkg = $pkg }
        Set-SwButtons $false
        $pkg.Result = 'Working...'; $dgPackages.Items.Refresh()
        $verb = 'Copying'; if ($Install) { $verb = 'Copying and installing' }
        Set-SwStatus "$verb '$($pkg.Name)' on $pc..." '#89B4FA'
    } catch {
        $script:SwJob = $null
        Set-SwButtons $true
        Set-SwStatus "Could not start: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-SoftwareJob {
    $job = $script:SwJob
    $script:SwJob = $null
    Set-SwButtons $true
    $res = $null
    try     { $res = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $res = [PSCustomObject]@{ Ok = $false; Computer = $txtSwStation.Text.Trim(); Package = $job.Pkg.Name; Action = ''; Message = $_.Exception.Message } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $res) { Set-SwStatus 'The request returned nothing.' '#F38BA8'; return }
    $when = (Get-Date).ToString('MM-dd HH:mm')
    $job.Pkg.Result = "$($res.Computer): $($res.Message) ($when)"
    $dgPackages.Items.Refresh()
    $state = 'Failed'
    if ($res.Ok) { $state = 'Copied'; if ($res.Action -eq 'Install') { $state = 'Installed' } }
    Add-HistoryEntry -ServiceName "$($res.Computer): $($res.Package)" -Group 'Software' -OldStatus '' -NewStatus $state -Note $res.Message
    if ($res.Ok) { Set-SwStatus "$($res.Package) on $($res.Computer): $($res.Message)" '#A6E3A1' }
    else         { Set-SwStatus "$($res.Package) on $($res.Computer): $($res.Message)" '#F38BA8' }
    if (-not $window.IsVisible) {
        try { $script:TrayIcon.ShowBalloonTip(6000, 'EMBED Software', "$($res.Package) on $($res.Computer): $($res.Message)", [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
    }
}
function Get-SafePackageName([string]$n) {
    $n = ($n -replace '[^A-Za-z0-9._ -]', '_').Trim(' .')
    if (-not $n) { $n = 'Package' }
    $base = $n; $i = 2
    while (@($script:Packages | Where-Object { $_.Name -eq $n }).Count -gt 0) { $n = "$base ($i)"; $i++ }
    return $n
}
$dgPackages.Add_CellEditEnding({
    # save after WPF has pushed the edited value into the package object
    $window.Dispatcher.BeginInvoke([Action]{ Save-AllConfig }, [System.Windows.Threading.DispatcherPriority]::Background) | Out-Null
})
$btnSwCopy.Add_Click({    Start-SoftwareJob $false })
$btnSwInstall.Add_Click({ Start-SoftwareJob $true })
$btnSwOpen.Add_Click({
    $pc = Get-SwStation; if (-not $pc) { return }
    $root = [string]$script:SoftwareConfig['StationRoot']
    $sub  = $root; $pkg = $dgPackages.SelectedItem
    if ($pkg) { $sub = Join-Path $root $pkg.Name }
    $unc = '\\' + $pc + '\' + $sub.Substring(0, 1) + '$' + $sub.Substring(2)
    Start-Process explorer.exe -ArgumentList "`"$unc`""
})
$btnSwRemove.Add_Click({
    $pkg = $dgPackages.SelectedItem
    if (-not $pkg) { Set-SwStatus 'Select a package first.' '#F9E2AF'; return }
    $ans = [System.Windows.MessageBox]::Show("Remove '$($pkg.Name)' from the package list?`r`n(Nothing is deleted from the server or stations.)", 'Remove package', 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }
    [void]$script:Packages.Remove($pkg)
    Save-AllConfig
    Set-SwStatus 'Package removed.' '#6C7086'
})
$btnPkgBrowse.Add_Click({
    $dlg = New-Object Microsoft.Win32.OpenFileDialog
    $dlg.Filter = 'Installers (*.exe;*.msi)|*.exe;*.msi|All files (*.*)|*.*'
    if ($txtPkgPath.Text -and (Test-Path -LiteralPath (Split-Path $txtPkgPath.Text -Parent) -ErrorAction SilentlyContinue)) { $dlg.InitialDirectory = Split-Path $txtPkgPath.Text -Parent }
    elseif (Test-Path -LiteralPath $script:EcsDir) { $dlg.InitialDirectory = $script:EcsDir }
    if ($dlg.ShowDialog($window)) {
        $txtPkgPath.Text = $dlg.FileName
        if (-not $txtPkgName.Text.Trim()) { $txtPkgName.Text = [IO.Path]::GetFileNameWithoutExtension($dlg.FileName) }
    }
})
$btnPkgAdd.Add_Click({
    $name = $txtPkgName.Text.Trim()
    $path = $txtPkgPath.Text.Trim().Trim('"')
    if (-not $name) { Set-SwStatus 'Enter a package name.' '#F38BA8'; return }
    if ($name -notmatch '^[A-Za-z0-9._ ()-]+$' -or $name -match '^\.+$') { Set-SwStatus 'Package name: letters, numbers, spaces, dots, dashes, underscores only.' '#F38BA8'; return }
    if (@($script:Packages | Where-Object { $_.Name -eq $name }).Count -gt 0) { Set-SwStatus "A package called '$name' already exists." '#F38BA8'; return }
    if (-not $path -or -not (Test-Path -LiteralPath $path -PathType Leaf)) { Set-SwStatus 'Installer file not found on this server.' '#F38BA8'; return }
    $script:Packages.Add((New-PackageObject $name $path ([bool]$chkPkgFolder.IsChecked) $txtPkgArgs.Text.Trim()))
    Save-AllConfig
    $txtPkgName.Clear(); $txtPkgPath.Clear(); $txtPkgArgs.Clear()
    Set-SwStatus "Added package '$name'." '#A6E3A1'
})
$btnPkgScan.Add_Click({
    $fb = New-Object System.Windows.Forms.FolderBrowserDialog
    $fb.Description = 'Pick the server folder that holds the installers'
    if (Test-Path -LiteralPath $script:EcsDir) { $fb.SelectedPath = $script:EcsDir }
    if ($fb.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { return }
    $root = $fb.SelectedPath.TrimEnd('\')
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Depth 2 -File -ErrorAction SilentlyContinue |
               Where-Object { $_.Extension -in '.exe', '.msi' } | Select-Object -First 60)
    $added = 0
    foreach ($f in $files) {
        if (@($script:Packages | Where-Object { $_.Installer -eq $f.FullName }).Count -gt 0) { continue }
        $inSub = ($f.DirectoryName.TrimEnd('\') -ne $root)
        $nm = $f.BaseName; if ($inSub) { $nm = "$($f.Directory.Name) - $($f.BaseName)" }
        $script:Packages.Add((New-PackageObject (Get-SafePackageName $nm) $f.FullName $inSub ''))
        $added++
    }
    if ($added -gt 0) { Save-AllConfig }
    Set-SwStatus "Scan found $($files.Count) installer(s), added $added. Double-click Install arguments to set the silent switches before using Copy + Install." '#A6E3A1'
})
$btnSwRootSave.Add_Click({
    $r = $txtSwRoot.Text.Trim().TrimEnd('\')
    if ($r -notmatch '^[A-Za-z]:\\[^*?"<>|]+$') { Set-SwStatus 'Station folder must be a local path like C:\EMBED\Installers' '#F38BA8'; return }
    $script:SoftwareConfig['StationRoot'] = $r
    $txtSwRoot.Text = $r
    Save-AllConfig
    Set-SwStatus "Station folder saved: $r" '#A6E3A1'
})
$btnDevSoftware.Add_Click({
    $dev = $dgDevices.SelectedItem
    if ($dev) { $txtSwStation.Text = Get-RemoteHostFor $dev }
    $tabSoftware.IsSelected = $true
})
# ------------------------------------------------------------
# STATION SNAPSHOT (Devices tab)
# Copies the newest log files from a station, zips them under Snapshots\Stations, and lists findings:
#   - lines that match the known-errors findings list (built in - see $script:DefaultFindings; the copy in
#     Dashboard\LogFindings.json is regenerated when FindingsVersion changes, keeping the old one as a .bak)
#   - any other ERROR / WARN / FATAL / Exception lines, grouped
#   - one line repeated thousands of times (log flooding), a log that stopped being written, the app version
# Logs are looked for in ECS7\<station>\Logs on this server first, then on the station (\\station\C$\...).
# ------------------------------------------------------------
$script:SsJob      = $null
$script:SsLast     = $null
$script:SsDevice   = $null
$script:SsList     = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$dgSsFindings.ItemsSource = $script:SsList
$script:SsAll      = @()      # every finding the last snapshot produced
$script:SsShowAll  = $false   # $false lists only the main finding
function Get-SsMainFinding {
    # "The main one" means the worst thing, not simply the first row: an Error always beats a
    # Warning, and among equals the one that happened most often wins.
    param($Findings)
    $list = @($Findings)
    if ($list.Count -eq 0) { return $null }
    $pick = @($list | Where-Object { $_.Severity -eq 'Error' } | Sort-Object -Property Times -Descending | Select-Object -First 1)
    if ($pick.Count -eq 0) { $pick = @($list | Where-Object { $_.Severity -eq 'Warning' } | Sort-Object -Property Times -Descending | Select-Object -First 1) }
    if ($pick.Count -eq 0) { $pick = @($list | Select-Object -First 1) }
    return $pick[0]
}
function Update-SsFindings {
    # The grid shows the main finding; everything stays in $script:SsAll, and the copied ticket
    # and the snapshot's 00_Findings.txt always contain all of it. Hiding a row never hides data.
    $script:SsList.Clear()
    $all = @($script:SsAll)
    if ($all.Count -eq 0) { $btnSsShowAll.Visibility = 'Collapsed'; return }
    if ($script:SsShowAll) {
        foreach ($f in $all) { $script:SsList.Add($f) }
        $btnSsShowAll.Content = 'Show Main Only'
    } else {
        $main = Get-SsMainFinding $all
        if ($main) { $script:SsList.Add($main) }
        $btnSsShowAll.Content = ('Show All ({0})' -f $all.Count)
    }
    if ($all.Count -gt 1) { $btnSsShowAll.Visibility = 'Visible' } else { $btnSsShowAll.Visibility = 'Collapsed' }
}
$script:FindingsFile = Join-Path $script:DataRoot 'LogFindings.json'
# Built-in known-errors list, from the team's EMBED_Known_Errors.txt. One entry per error:
#   Text  - plain text to look for (escaped for you)
#   Re    - a real regular expression, for wording a plain "contains" cannot express
#   Steps - the resolution steps, in order: the grid shows the first, the detail pane shows all
# A phrase that also appears on healthy hardware belongs in Re with a guard, not in Text. The note
# acceptor poll writes "no devices found" when it is idle but "2 devices found" when it is working,
# so a plain "devices found" would report a healthy kiosk as broken.
# Bump FindingsVersion when this list changes. The file under Dashboard\ is rewritten to match on
# the next snapshot and the old one is kept as a .bak, so new errors reach every site on upgrade.
$script:FindingsVersion = 4
$script:DefaultFindings = @(
    [ordered]@{ Id = 'KIOSK-001'; Severity = 'Error'; Source = 'Kiosk'; Finding = 'STR reader error / disconnected'
                Text  = @('STR-Ethernet error', 'STR disconnected', 'SmartTouchReader failed to initialise', 'error creating a socket for comms')
                Steps = @('Verify the Ethernet USB connection',
                          'Check the NCPA.cpl config for the correct IP config (IP 172.16.254.2, Subnet 255.255.255.252)') }
    [ordered]@{ Id = 'KIOSK-002'; Severity = 'Error'; Source = 'Kiosk'; Finding = 'Note acceptor not connecting'
                Text  = @('Note Validator Not Responding', 'Vald Sensor Fault')
                Steps = @('Verify the note acceptor type - GBA or MEI',
                          'GBA - Verify the connection to the USB dongle',
                          'GBA - Verify Serial Module is running and communication to the system is showing',
                          'GBA - Verify Astrosys and CCtalk are enabled in GURU Manage Applications',
                          'MEI - Verify the connection to the IO board',
                          'Verify COM port selections in Device Manager match the GURU COM ports',
                          'Device Manager -> Serial Device (Properties) -> Details -> Property (Select Hardware Ids) -> Value = 2&2 (Coin acceptor) / 2&1 (Bill acceptor)') }
    [ordered]@{ Id = 'KIOSK-004'; Severity = 'Warning'; Source = 'Kiosk'; Finding = 'Card dispenser error'
                Text  = @('Unable to dispense cards', 'Card Dispenser is currently not working', 'ERROR RETRIEVING AVAILABLE CARDS')
                Steps = @('Check the card hopper - refill if low',
                          'Check for jammed or badly loaded cards and reload',
                          'Verify the dispenser is powered and connected',
                          'If errors continue after reload, the dispenser hardware may be failing') }
    [ordered]@{ Id = 'KIOSK-005'; Severity = 'Error'; Source = 'Kiosk'; Finding = 'No payment method configured'
                Text  = @('configure at least one form of payment acceptance')
                Steps = @('Verify EPG / PIN pad setup on the kiosk',
                          'Verify note/coin acceptors are connected and detected',
                          'Check drivers and COM ports in Device Manager match GURU') }
    [ordered]@{ Id = 'KIOSK-007'; Severity = 'Error'; Source = 'Kiosk'; Finding = 'Invalid station number'
                Text  = @('invalid station number')
                Steps = @('Verify the station number configured on the kiosk matches GURU / the till setup') }
    [ordered]@{ Id = 'PRIZES-001'; Severity = 'Error'; Source = 'Prizes'; Finding = 'Scanner error (any scanner model/color)'
                Text  = @('unknown barcode', 'Error Opening Serial Port')
                Steps = @('Check the scanner cable / cradle connection',
                          'Verify the scanner COM port in Device Manager matches the COM port in GURU',
                          'If still failing, reset the scanner/cradle and reload the Embed config') }
    [ordered]@{ Id = 'PRIZES-006'; Severity = 'Error'; Source = 'Prizes'; Finding = 'Unable to exit application'
                Text  = @('Unable to Exit Application', 'Exit Application Unavailable')
                Steps = @('Finish or cancel any open/parked transaction, then exit',
                          'Verify the user has permission to exit the application') }
    [ordered]@{ Id = 'POS-001'; Severity = 'Error'; Source = 'POS'; Finding = 'Bad Request on SALES launch'
                Text  = @('Bad Request')
                Steps = @('Chrome Local Network Access check (Chrome 142+)',
                          'Disable the Local Network Access flag in Chrome and relaunch') }
    [ordered]@{ Id = 'PAYMENT-001'; Severity = 'Error'; Source = ''; Finding = 'PIN pad not connected'
                Text  = @('ClientNotConnectedToServer', 'Unable to open a connection', 'UnableToOpenConnection', 'Pipeline is closed')
                Steps = @('Check the PIN pad power and cable connection',
                          'Verify the PIN pad config in EPG',
                          'Restart EPG') }
)
function New-BuiltinFindings {
    $tmp = @()
    foreach ($d in $script:DefaultFindings) {
        $parts = @()
        if ($d.Contains('Text')) { foreach ($t in @($d['Text'])) { if ($t) { $parts += [regex]::Escape([string]$t) } } }
        if ($d.Contains('Re'))   { foreach ($r in @($d['Re']))   { if ($r) { $parts += [string]$r } } }   # the whole entry is grouped below
        if ($parts.Count -eq 0) { continue }
        $m = ($parts -join '|'); if ($parts.Count -gt 1) { $m = '(?:' + $m + ')' }
        $steps = @(); if ($d.Contains('Steps')) { $steps = @($d['Steps']) }
        $fix = ''
        if ($steps.Count -eq 1) { $fix = [string]$steps[0] }
        elseif ($steps.Count -gt 1) { $fix = (0..($steps.Count - 1) | ForEach-Object { '{0}) {1}' -f ($_ + 1), $steps[$_] }) -join "`r`n" }
        $spec = ($parts | ForEach-Object { $_.Length } | Measure-Object -Maximum).Maximum
        $tmp += [pscustomobject]@{
            Spec = $spec
            Rule = [ordered]@{ Id = [string]$d['Id']; Match = $m; Regex = $true; Severity = [string]$d['Severity']
                               Finding = [string]$d['Finding']; Fix = $fix; Source = [string]$d['Source'] }
        }
    }
    # the reader stops at the first rule that matches, so the most specific wording goes first
    return @($tmp | Sort-Object -Property Spec -Descending | ForEach-Object { $_.Rule })
}
function Get-RepeatNote {
    # Turns "hit 8640 times" into "about every 10s", so a retry loop reads as one fault at a
    # steady rate instead of an ever-growing number. Returns '' when there is nothing to say.
    param($First, $Last, $Times)
    $n = 0
    if (-not [int]::TryParse([string]$Times, [ref]$n) -or $n -lt 3) { return '' }
    try {
        $a = [datetime]::ParseExact([string]$First, 'yyyy-MM-dd HH:mm:ss', $null)
        $b = [datetime]::ParseExact([string]$Last, 'yyyy-MM-dd HH:mm:ss', $null)
        $span = ($b - $a).TotalSeconds
        if ($span -le 0) { return '' }
        $per = $span / ($n - 1)
        if ($per -ge 3600) { return ('about every {0:N1} hours' -f ($per / 3600)) }
        if ($per -ge 60)   { return ('about every {0:N0} min' -f [math]::Round($per / 60)) }
        return ('about every {0:N0}s' -f $per)
    } catch { return '' }
}
function Get-StationFindingRules {
    # The file is written by this script, so no site ever needs a findings file copied to it.
    # When FindingsVersion moves on the old file is kept as a .bak and the new list is written:
    # hand edits stay recoverable, but the shipped list always wins on upgrade.
    $upgraded = $false
    $haveFile = Test-Path -LiteralPath $script:FindingsFile
    $rewrite  = -not $haveFile
    if ($haveFile) {
        $doc = $null
        try { $doc = Get-Content -LiteralPath $script:FindingsFile -Raw | ConvertFrom-Json } catch { $doc = $null }
        $ver = 0
        if ($doc -and -not ($doc -is [array]) -and -not ($doc -is [System.Collections.IList])) {
            $p = $doc.PSObject.Properties['Version']
            if ($p -and $null -ne $p.Value) { [void][int]::TryParse([string]$p.Value, [ref]$ver) }
        }
        if ($ver -lt $script:FindingsVersion) { $rewrite = $true; $upgraded = $true }
    }
    if ($rewrite) {
        try {
            if (-not (Test-Path -LiteralPath $script:DataRoot)) { New-Item -ItemType Directory -Path $script:DataRoot -Force | Out-Null }
            if ($haveFile) {
                $bak = '{0}.{1}.bak' -f $script:FindingsFile, (Get-Date).ToString('yyyyMMdd_HHmmss')
                Copy-Item -LiteralPath $script:FindingsFile -Destination $bak -Force -ErrorAction Stop
            }
            $newDoc = [ordered]@{ Version = $script:FindingsVersion; Entries = @(New-BuiltinFindings) }
            (ConvertTo-Json -InputObject $newDoc -Depth 6) | Set-Content -LiteralPath $script:FindingsFile -Encoding UTF8
        } catch { $upgraded = $false }
    }
    $rules = @(); $bad = 0
    try {
        $doc = Get-Content -LiteralPath $script:FindingsFile -Raw | ConvertFrom-Json
        if ($doc -is [array] -or $doc -is [System.Collections.IList]) { $raw = @($doc) }
        else {
            $p = $doc.PSObject.Properties['Entries']
            if ($p -and $null -ne $p.Value) { $raw = @($p.Value) } else { $raw = @($doc) }
        }
    } catch { $raw = @(); $bad++ }
    foreach ($x in $raw) {
        if (-not $x) { continue }
        $get = { param($n) $p = $x.PSObject.Properties[$n]; if ($p -and $null -ne $p.Value) { [string]$p.Value } else { '' } }
        $m = & $get 'Match'
        if (-not $m) { $bad++; continue }
        $isRx = ((& $get 'Regex') -eq 'True')
        if ($isRx) { try { [void][regex]::new($m) } catch { $bad++; continue } }
        $sev = & $get 'Severity'; if ($sev -notin @('Error', 'Warning', 'Info')) { $sev = 'Error' }
        $fd  = & $get 'Finding';  if (-not $fd) { $fd = $m }
        $rules += @{ Match = $m; Regex = $isRx; Severity = $sev; Finding = $fd; Fix = (& $get 'Fix'); Source = (& $get 'Source') }
    }
    return @{ Rules = $rules; Bad = $bad; Upgraded = $upgraded }
}
# Which logs to pull. A station only ever gets the logs of the system it actually runs, and the dashboard works that
# out from the station itself - there is nothing to tick on screen.
#   Kiosk station  -> ECS7\Kiosk\Logs
#   RedPOS station -> ECS7\POS\Logs (SALES) plus the prizes logs (ECS7\POS\RedPro\Logs, or ECS7\RedPro\Logs)
# Every source also reads its own files out of ECS7\Logs. The apps write a few startup lines into their own folder and
# then switch to "Standard Logging" in the ESAdmin folder, with the station name in front of the file name
# (PRIZES_REDPRO1_2026-11-05.0.log, SALES_POS1_..., Kiosk1 Log ...). The application-folder log then holds only the
# startup, so a fault logged minutes later is only ever in ECS7\Logs. 'Shared' lists the name patterns that mark this
# source's files there; the other sources' files in that folder are left alone. RedPro also keeps a separate
# "RedPro - Error Log - <date>.log" for its crashes, which is why PRIZES' patterns include RedPro*.
$script:StationProfiles = [ordered]@{
    Kiosk  = @{ Key = 'Kiosk';  Label = 'Kiosk';           Folders = @('Kiosk\Logs');                    Preferred = 'Kiosk*';  Shared = 'Kiosk*' }
    POS    = @{ Key = 'POS';    Label = 'POS';             Folders = @('POS\Logs');                      Preferred = 'SALES*';  Shared = 'SALES*' }
    Prizes = @{ Key = 'Prizes'; Label = 'Prizes (RedPro)'; Folders = @('POS\RedPro\Logs', 'RedPro\Logs'); Preferred = 'PRIZES*'; Shared = @('PRIZES*', 'RedPro*'); Sweep = @('PRIZES*', 'RedPro*'); Always = @('*Error Log*') }
}
# What a station of each type runs. A REDPOS till runs the POS (SALES) logs plus the prizes (RedPro) logs, a REDPRO
# machine runs only the prizes logs, and a kiosk only its own. The type decides which of those sources get read.
$script:StationTypes = [ordered]@{
    Kiosk  = @{ Label = 'Kiosk';  Sources = @('Kiosk') }
    RedPOS = @{ Label = 'RedPOS'; Sources = @('POS', 'Prizes') }
    RedPro = @{ Label = 'RedPro'; Sources = @('Prizes') }
}
# Station name hints. Only used to break a tie when one PC happens to have more than one system's logs on disk.
# REDPRO and REDPOS cannot match each other's names, so the order between them does not matter.
$script:StationTypeNames = [ordered]@{
    RedPOS = '^(REDPOS|REDPOSITION|RPOS|POS)[-_]?\d+'
    RedPro = '^REDPRO'
    Kiosk  = '^KIOSK'
}
# Runs in a background runspace. Works out which system the station runs, pulls the newest logs of that system only,
# zips them, and lists findings. A log type the station does not have is skipped without a word.
$script:StationSnapScript = {
    param($target, $hostName, $count, $workDir, $rules, $ecsDir, $cfg)
    $o = [ordered]@{
        Ok = $false; Error = ''; NotFound = $false; Host = $hostName; StationType = ''
        Source = ''; Sources = @(); Files = @(); Findings = @(); Versions = @{}; Version = ''; Lines = 0; Zip = ''
        Probed = @()
    }
    $profiles = $cfg.Profiles
    $types    = $cfg.Types
    $nameHints = $cfg.Names
    $override = [string]$cfg.Override
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function New-Hit($sev, $finding, $fix, $src) {
        @{ Severity = $sev; Source = $src; Finding = $finding; Fix = $fix; Times = 0; First = ''; Last = ''; Sample = '' }
    }
    # "12 times" on its own hides that it is one fault every 10 seconds. Same wording as the
    # dashboard side (Get-RepeatNote) - this copy has to live in the runspace.
    function Get-RepeatNote($first, $last, $times) {
        $n = 0
        if (-not [int]::TryParse([string]$times, [ref]$n) -or $n -lt 3) { return '' }
        try {
            $a = [datetime]::ParseExact([string]$first, 'yyyy-MM-dd HH:mm:ss', $null)
            $b = [datetime]::ParseExact([string]$last, 'yyyy-MM-dd HH:mm:ss', $null)
            $span = ($b - $a).TotalSeconds
            if ($span -le 0) { return '' }
            $per = $span / ($n - 1)
            if ($per -ge 3600) { return ('about every {0:N1} hours' -f ($per / 3600)) }
            if ($per -ge 60)   { return ('about every {0:N0} min' -f [math]::Round($per / 60)) }
            return ('about every {0:N0}s' -f $per)
        } catch { return '' }
    }
    # 'SALES_2026-02-25.0.log' -> 'SALES' ; 'PRIZES_Cashier1_2026-02-25.0.log' -> 'PRIZES_Cashier1'
    # 'RedPro - Error Log - 2026-11-05.log' -> 'RedPro - Error Log' (that one has no instance number after the date)
    function Get-LogFamily([string]$n) {
        $x = $n -replace '\.(log|txt)$', ''
        $x = $x -replace '\s*\d{4}-\d{2}-\d{2}\.\d+$', ''
        $x = $x -replace '\s*-\s*\d{4}-\d{2}-\d{2}$', ''
        $x = $x -replace '_\d{8}\.\d+$', ''
        $x = $x -replace '\.\d+$', ''
        return $x.Trim()
    }
    try {
        # 1) Work out the PC's real hostname, then where its ECS7 folder is.
        function Get-ActualHostName([string]$Name, [string]$Addr) {
            if ($Name -notmatch '^\d{1,3}(\.\d{1,3}){3}$') { return ($Name -split '\.')[0] }
            try {
                $dt = [System.Net.Dns]::GetHostEntryAsync($Name)
                if ($dt.Wait(3000)) {
                    $h = ([string]$dt.Result.HostName -split '\.')[0]
                    if ($h -and $h -notmatch '^\d{1,3}(\.\d{1,3}){3}$') { return $h }
                }
            } catch {}
            try {
                $cs = New-CimSession -ComputerName $Addr -SessionOption (New-CimSessionOption -Protocol Dcom) -OperationTimeoutSec 8 -ErrorAction Stop
                try {
                    $n = [string](Get-CimInstance -CimSession $cs -ClassName Win32_ComputerSystem -ErrorAction Stop).Name
                    if ($n) { return $n }
                } finally { Remove-CimSession -CimSession $cs -ErrorAction SilentlyContinue }
            } catch {}
            return $Name
        }
        $hostName = Get-ActualHostName $hostName $target
        $o.Host   = $hostName
        $isLocal  = ($hostName -ieq $env:COMPUTERNAME) -or ($target -in @('localhost', '127.0.0.1'))
        if (-not $isLocal) {
            foreach ($nic in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
                foreach ($ua in $nic.GetIPProperties().UnicastAddresses) { if ($ua.Address.ToString() -eq $target) { $isLocal = $true } }
            }
        }
        if ($isLocal) {
            $rootDir = $ecsDir
        } else {
            $reach = $false
            $tc = New-Object System.Net.Sockets.TcpClient
            try { $t = $tc.ConnectAsync($target, 445); if ($t.Wait(2500) -and $tc.Connected) { $reach = $true } } catch {} finally { $tc.Close() }
            if (-not $reach) { throw "$target did not answer on port 445 (file sharing), so the logs on $hostName cannot be reached." }
            $rootDir = "\\$target\C$\Program Files (x86)\ECS7"
            if (-not (Test-Path -LiteralPath $rootDir)) { throw "Could not open $rootDir - your account needs admin rights on the station." }
        }

        # 2) Probe every log source: which of its folders exist, and how old is its newest log? The application
        #    folder and the ESAdmin folder (ECS7\Logs) are both read, because once the app switches to standard
        #    logging the live log is the one in ECS7\Logs and the application folder keeps only the startup lines.
        $probe = @{}
        $probeNotes = @()
        foreach ($key in @($profiles.Keys)) {
            $prof  = $profiles[$key]
            $dirs  = @()
            $found = @()
            $tried = @()
            $errs  = @()
            foreach ($sub in @($prof.Folders)) {
                $cand = Join-Path $rootDir $sub
                $tried += $sub
                if (-not (Test-Path -LiteralPath $cand)) { continue }
                $dirs += $cand
                try {
                    $found += @(Get-ChildItem -LiteralPath $cand -File -Recurse -Depth 1 -ErrorAction Stop |
                                Where-Object { $_.Extension -in @('.log', '.txt') })
                } catch { $errs += ('{0} could not be read: {1}' -f $sub, (Get-Deepest $_)) }
            }
            if ($prof.ContainsKey('Shared')) {
                $shared = Join-Path $rootDir 'Logs'
                $tried += 'Logs'
                if ((Test-Path -LiteralPath $shared) -and ($shared -notin $dirs)) {
                    $pats = @($prof.Shared)
                    $own  = @(Get-ChildItem -LiteralPath $shared -File -ErrorAction SilentlyContinue | Where-Object {
                                 $f = $_
                                 ($f.Extension -in @('.log', '.txt')) -and (@($pats | Where-Object { $f.Name -like $_ }).Count -gt 0)
                             })
                    if ($own.Count -gt 0) { $dirs += $shared; $found += $own }
                }
            }
            $found = @($found | Sort-Object LastWriteTime -Descending)
            if ($found.Count -eq 0 -and $prof.ContainsKey('Sweep')) {
                # Last resort: the install is not where it usually is. Look once, shallow, under ECS7 for this
                # source's own log names and say where they turned up, rather than reporting a station as having
                # no prizes logs when it plainly does.
                $spats = @($prof.Sweep)
                $swept = @(Get-ChildItem -LiteralPath $rootDir -File -Recurse -Depth 3 -ErrorAction SilentlyContinue | Where-Object {
                              $f = $_
                              ($f.Extension -in @('.log', '.txt')) -and (@($spats | Where-Object { $f.Name -like $_ }).Count -gt 0)
                          })
                if ($swept.Count -gt 0) {
                    $found = @($swept | Sort-Object LastWriteTime -Descending)
                    foreach ($sd in @($swept | ForEach-Object { Split-Path -Path $_.FullName -Parent } | Sort-Object -Unique)) {
                        if ($sd -and $sd -notin $dirs) { $dirs += $sd }
                    }
                    $probeNotes += ('{0}: usual folders empty, found logs by searching under ECS7' -f $prof.Label)
                }
            }
            if ($found.Count -eq 0) {
                # say where it was looked for: a source that is silently skipped is impossible to troubleshoot
                $probeNotes += ('{0}: no logs found - looked in {1}' -f $prof.Label, ($tried -join ', '))
                foreach ($er in $errs) { $probeNotes += ('{0}: {1}' -f $prof.Label, $er) }
                continue
            }
            $probeNotes += ('{0}: {1} file(s) found in {2}' -f $prof.Label, $found.Count, ($dirs -join '; '))
            foreach ($er in $errs) { $probeNotes += ('{0}: {1}' -f $prof.Label, $er) }
            $newest = $found | Select-Object -First 1
            $probe[$key] = [PSCustomObject]@{
                Key = $key; Label = $prof.Label; Folder = ($dirs -join '; '); Files = $found
                NewestHours = ((Get-Date) - [datetime]$newest.LastWriteTime).TotalHours
            }
        }
        $o.Probed = $probeNotes
        if ($probe.Count -eq 0) {
            $o.NotFound = $true
            throw ("No Kiosk, POS or Prizes logs were found on {0}. {1}" -f $hostName, ($probeNotes -join '; '))
        }

        # 3) Which system does this station run? Only that system's logs are pulled.
        # The station name is the strongest hint: a REDPOS1 is a RedPOS and never a kiosk. Only when the name says
        # nothing do we work it out from which logs are on disk and which were written today.
        $hinted = ''
        foreach ($n in @($nameHints.Keys)) { if ($hostName -match [string]$nameHints[$n]) { $hinted = $n; break } }
        $stationType = ''
        $useKeys = @()
        if ($override -and $override -ne 'Auto' -and $types.Contains($override)) {
            $stationType = $override
            $useKeys = @($types[$override].Sources | Where-Object { $probe.ContainsKey($_) })
        } elseif ($hinted -and $types.Contains($hinted)) {
            $have = @($types[$hinted].Sources | Where-Object { $probe.ContainsKey($_) })
            if ($have.Count -gt 0) { $stationType = $hinted; $useKeys = $have }
        }
        if ($useKeys.Count -eq 0) {
            $best = ''; $bestScore = -1
            foreach ($t in @($types.Keys)) {
                $need = @($types[$t].Sources)
                $have = @($need | Where-Object { $probe.ContainsKey($_) })
                if ($have.Count -ne $need.Count) { continue }             # this station is missing part of that set
                $fresh = @($need | Where-Object { $probe[$_].NewestHours -le 24 }).Count
                $score = $fresh * 10 + $have.Count                        # logs written today identify the system best
                if ($score -gt $bestScore) { $best = $t; $bestScore = $score }
            }
            if ($best) { $stationType = $best; $useKeys = @($types[$best].Sources | Where-Object { $probe.ContainsKey($_) }) }
        }
        if ($useKeys.Count -eq 0) {
            $useKeys = @($probe.Keys)                                     # partial set: take whatever this PC has
            if (-not $stationType) { $stationType = 'Unknown' }
        }
        $o.StationType = $stationType

        # 4) Copy the newest files of the chosen sources. One file per log family, so four cashier logs cannot push
        #    the main SALES / PRIZES log out of the list.
        $logDir = Join-Path $workDir 'Logs'
        New-Item -ItemType Directory -Path $logDir -Force | Out-Null
        $copies = @()
        $used   = @()
        $labels = @{}
        foreach ($key in $useKeys) {
            $p    = $probe[$key]
            $prof = $profiles[$key]
            $pick = @()
            $pref = [string]$prof.Preferred
            if ($pref) {
                $first = $p.Files | Where-Object { $_.Name -like $pref } | Select-Object -First 1
                if ($first) { $pick += $first }
            }
            $seen = @{}
            foreach ($f in $pick) { $seen[(Get-LogFamily $f.Name)] = $true }
            foreach ($f in @($p.Files)) {
                if ($pick.Count -ge $count) { break }
                $fam = Get-LogFamily $f.Name
                if ($seen.ContainsKey($fam)) { continue }
                $seen[$fam] = $true
                $pick += $f
            }
            # The RedPro error log is only written when something fails, so it always loses the race for the last
            # slot against the live cashier logs (a RedPOS has six families and five slots). It is pulled anyway:
            # it is the file that says what broke.
            if ($prof.ContainsKey('Always')) {
                $apats = @($prof.Always)
                foreach ($af in @($p.Files)) {
                    if (@($apats | Where-Object { $af.Name -like $_ }).Count -eq 0) { continue }
                    # one per family, so two weeks of old error logs are not dragged in as well
                    $afam = Get-LogFamily $af.Name
                    if ($seen.ContainsKey($afam)) { continue }
                    $seen[$afam] = $true
                    $pick += $af
                }
            }
            $destDir = Join-Path $logDir $key
            New-Item -ItemType Directory -Path $destDir -Force | Out-Null
            foreach ($f in $pick) {
                $dest = Join-Path $destDir $f.Name
                $in = [System.IO.File]::Open($f.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, ([System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete))
                try { $out = [System.IO.File]::Create($dest); try { $in.CopyTo($out) } finally { $out.Dispose() } } finally { $in.Dispose() }
                $copies += [PSCustomObject]@{ Path = $dest; Key = $key; Label = $p.Label }
                $o.Files += [PSCustomObject]@{ Name = $f.Name; Source = $p.Label; Size = $f.Length; Written = $f.LastWriteTime }
            }
            $used += ('{0} ({1})' -f $p.Label, $p.Folder)
            $labels[$key] = $p.Label
        }
        $o.Sources = @($used)
        $o.Source  = ($used -join '; ')
        if ($copies.Count -eq 0) { $o.NotFound = $true; throw ("No logs could be copied from {0}." -f $hostName) }

        # 5) Read every copied line once, tagged with the log type it came from
        $rx = @{}
        for ($i = 0; $i -lt $rules.Count; $i++) { if ($rules[$i].Regex) { $rx[$i] = [regex]::new([string]$rules[$i].Match, 'IgnoreCase') } }
        $ruleHits  = @{}
        $otherHits = @{}
        $msgCount  = New-Object 'System.Collections.Generic.Dictionary[string,int]'
        $msgFirst  = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        $msgLast   = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        $msgSrc    = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        $ic = [System.StringComparison]::OrdinalIgnoreCase
        # The RedPro error log ("RedPro - Error Log - <date>.log") is not one line per event: it is a block per
        # error, and the text naming the fault sits two lines under "ECS Debug Message:". It has no severity column
        # and no "Exception" keyword, so read as plain lines it looks like ordinary chatter and a real fault would
        # never be listed. These blocks are turned into a finding of their own.
        $dbgWait    = $false
        $dbgPending = ''
        foreach ($cp in $copies) {
            $sr = New-Object System.IO.StreamReader($cp.Path)
            try {
                while ($null -ne ($line = $sr.ReadLine())) {
                    if ($line.Length -eq 0) { continue }
                    $o.Lines++
                    if ($line.Trim() -eq 'ECS Debug Message:') { $dbgWait = $true; continue }
                    if ($dbgWait) {
                        if ($line -match '^=+\s*$') { continue }             # the underline under the heading
                        $dbgPending = $line.Trim(); $dbgWait = $false
                    }
                    $ts = ''; $lvl = ''; $msg = $line
                    $bar = $line.IndexOf(' | ')
                    if ($bar -gt 0 -and $bar -lt 48) {
                        $head = $line.Substring(0, $bar); $msg = $line.Substring($bar + 3)
                        if ($head.Length -ge 19) { $ts = $head.Substring(0, 19) }
                        $sp = $head.LastIndexOf(' '); if ($sp -ge 0) { $lvl = $head.Substring($sp + 1).ToUpperInvariant() }
                    }
                    if ($msg.StartsWith('Application version ')) {
                        $o.Version = $msg.Substring(20).Trim()
                        $o.Versions[$cp.Key] = $o.Version
                    }
                    if ($msgCount.ContainsKey($msg)) { $msgCount[$msg]++; $msgLast[$msg] = $ts }
                    elseif ($msgCount.Count -lt 20000) { $msgCount[$msg] = 1; $msgFirst[$msg] = $ts; $msgLast[$msg] = $ts; $msgSrc[$msg] = $cp.Key }
                    $hitIdx = -1
                    for ($i = 0; $i -lt $rules.Count; $i++) {
                        if ($rules[$i].Source -and ([string]$rules[$i].Source -ne $cp.Key)) { continue }
                        if ($rx.ContainsKey($i)) { if ($rx[$i].IsMatch($line)) { $hitIdx = $i; break } }
                        elseif ($line.IndexOf([string]$rules[$i].Match, $ic) -ge 0) { $hitIdx = $i; break }
                    }
                    if ($hitIdx -ge 0) {
                        if (-not $ruleHits.ContainsKey($hitIdx)) {
                            $r = $rules[$hitIdx]
                            $ruleHits[$hitIdx] = New-Hit $r.Severity $r.Finding $r.Fix $cp.Label
                            $ruleHits[$hitIdx].First = $ts
                            $ruleHits[$hitIdx].Sample = $line
                        }
                        $h = $ruleHits[$hitIdx]; $h.Times++; $h.Last = $ts
                        $dbgPending = ''                                  # a rule already names this fault
                        continue
                    }
                    $isErr = ($lvl -in @('ERROR', 'FATAL', 'WARN', 'WARNING')) -or ($line.IndexOf('Exception', $ic) -ge 0)
                    if ($isErr) {
                        $key = $cp.Key + '|' + ($msg -replace '\d+', '#')
                        if ($key.Length -gt 200) { $key = $key.Substring(0, 200) }
                        if (-not $otherHits.ContainsKey($key)) {
                            if ($otherHits.Count -ge 500) { continue }
                            $sev = if ($lvl -in @('WARN', 'WARNING')) { 'Warning' } else { 'Error' }
                            $otherHits[$key] = New-Hit $sev ("Log error: " + $(if ($msg.Length -gt 120) { $msg.Substring(0, 120) + '...' } else { $msg })) 'Not in the findings list yet - check the log line below, and add it to the list once you know the fix.' $cp.Label
                            $otherHits[$key].First = $ts
                            $otherHits[$key].Sample = $line
                        }
                        $h = $otherHits[$key]; $h.Times++; $h.Last = $ts
                    }
                    if ($dbgPending) {
                        # an error block from the RedPro error log that no rule names
                        $dkey = $cp.Key + '|DBG|' + $dbgPending
                        if (-not $otherHits.ContainsKey($dkey) -and $otherHits.Count -lt 500) {
                            $otherHits[$dkey] = New-Hit 'Error' ('Log error: ' + $dbgPending) 'Not in the findings list yet - check the log line below, and add it to the list once you know the fix.' $cp.Label
                            $otherHits[$dkey].First = $ts
                            $otherHits[$dkey].Sample = $line
                        }
                        if ($otherHits.ContainsKey($dkey)) { $h = $otherHits[$dkey]; $h.Times++; $h.Last = $ts }
                        $dbgPending = ''
                    }
                }
            } finally { $sr.Dispose() }
        }

        # 6) Findings
        $out = @()
        foreach ($h in @($ruleHits.Values | Sort-Object { $_.Times } -Descending)) { $out += $h }
        foreach ($h in @($otherHits.Values | Sort-Object { $_.Times } -Descending | Select-Object -First 15)) { $out += $h }
        # Log flooding: one line making up most of what was read
        if ($msgCount.Count -gt 0 -and $o.Lines -ge 2000) {
            $top = $null; $topN = 0
            foreach ($k in $msgCount.Keys) { if ($msgCount[$k] -gt $topN) { $top = $k; $topN = $msgCount[$k] } }
            if ($topN -ge 2000 -and ($topN / $o.Lines) -ge 0.5) {
                $rate = ''
                try {
                    $a = [datetime]::ParseExact($msgFirst[$top], 'yyyy-MM-dd HH:mm:ss', $null); $b = [datetime]::ParseExact($msgLast[$top], 'yyyy-MM-dd HH:mm:ss', $null)
                    $mins = ($b - $a).TotalMinutes; if ($mins -ge 1) { $rate = ', about {0:N0} per minute' -f ($topN / $mins) }
                } catch {}
                $short = if ($top.Length -gt 80) { $top.Substring(0, 80) + '...' } else { $top }
                $h = New-Hit 'Warning' ("Log flooding: the same line repeats ({0:N0} times{1}): ""{2}""" -f $topN, $rate, $short) 'The app may be restarting over and over, or its logging is stuck. Check it stays open on the station, restart it, and escalate with this snapshot if it keeps happening.' $msgSrc[$top]
                $h.Times = $topN; $h.First = $msgFirst[$top]; $h.Last = $msgLast[$top]; $h.Sample = $top
                $out += $h
            }
        }
        # Per log type that was pulled: is its newest file still being written?
        foreach ($g in @($o.Files | Group-Object Source)) {
            $newest = $g.Group | Sort-Object Written -Descending | Select-Object -First 1
            if ($newest -and ((Get-Date) - [datetime]$newest.Written).TotalHours -ge 2) {
                $hours = ((Get-Date) - [datetime]$newest.Written).TotalHours
                $h = New-Hit 'Warning' ("Newest {0} log was last written {1} ({2:N0} hours ago)" -f $g.Name, ([datetime]$newest.Written).ToString('yyyy-MM-dd HH:mm'), $hours) 'That app may not be running on the station. Check it is open, or restart it.' $g.Name
                $h.Times = 1; $h.Last = ([datetime]$newest.Written).ToString('yyyy-MM-dd HH:mm:ss'); $h.Sample = $newest.Name
                $out += $h
            }
        }
        foreach ($k in @($o.Versions.Keys | Sort-Object)) {
            $lbl = $k; if ($labels.ContainsKey($k)) { $lbl = $labels[$k] }
            $h = New-Hit 'Info' "$lbl app version $($o.Versions[$k])" '' $lbl; $h.Times = 1; $out += $h
        }
        if (@($out | Where-Object { $_.Severity -in @('Error', 'Warning') }).Count -eq 0) {
            $h = New-Hit 'OK' 'No known errors found in the pulled logs' '' ''; $h.Times = 0; $out = @($h) + $out
        }
        $o.Findings = @($out | ForEach-Object { [PSCustomObject]$_ })

        # 7) Findings file + zip
        $txt = @("Station snapshot - $hostName ($stationType)", "Created:  $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))", "Logs from: $($o.Source)")
        foreach ($pn in @($o.Probed)) { $txt += "  $pn" }
        $txt += @("Lines read: $($o.Lines)", "")
        foreach ($f in $o.Findings) {
            $tag = ''; if ($f.Source) { $tag = "[$($f.Source)] " }
            $txt += ("{0}{1}  (x{2}, last {3})" -f $tag, "[$($f.Severity)] $($f.Finding)", $f.Times, $f.Last)
            $rep = Get-RepeatNote $f.First $f.Last $f.Times
            if ($rep) { $txt += "    Repeat rate: $rep" }
            if ($f.Fix) { $txt += "    What to try: $($f.Fix)" }
            if ($f.Sample) { $txt += "    Log line: $($f.Sample)" }
            $txt += ''
        }
        $txt += 'Files copied:'
        foreach ($f in $o.Files) { $txt += ("  [{0}] {1}  ({2:N0} KB, written {3})" -f $f.Source, $f.Name, ($f.Size / 1KB), ([datetime]$f.Written).ToString('yyyy-MM-dd HH:mm')) }
        $txt | Set-Content (Join-Path $workDir '00_Findings.txt') -Encoding UTF8
        $leaf  = Split-Path $workDir -Leaf
        $stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
        if ($leaf -match '(\d{8}_\d{6})$') { $stamp = $Matches[1] }
        $zip = Join-Path (Split-Path $workDir -Parent) ('Station_{0}_{1}.zip' -f ($hostName -replace '[^A-Za-z0-9._-]', '_'), $stamp)
        Compress-Archive -Path (Join-Path $workDir '*') -DestinationPath $zip -Force
        Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
        $o.Zip = $zip
        $o.Ok = $true
    } catch {
        $o.Error = Get-Deepest $_
        Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    [PSCustomObject]$o
}
function Set-SsStatus([string]$text, [string]$hex) { $txtSsStatus.Text = $text; $txtSsStatus.Foreground = ColorBrush $hex }
function Remove-OldStationSnapshots {
    $dir = Join-Path $script:SnapshotRoot 'Stations'
    if (-not (Test-Path -LiteralPath $dir)) { return }
    $keep = [int]$script:SnapshotConfig['KeepCount']; $days = [int]$script:SnapshotConfig['MaxAgeDays']
    $cut  = (Get-Date).AddDays(-$days)
    $byHost = Get-ChildItem -LiteralPath $dir -Filter 'Station_*.zip' | Group-Object { ($_.BaseName -replace '_\d{8}_\d{6}$', '') }
    foreach ($g in $byHost) {
        $i = 0
        foreach ($z in @($g.Group | Sort-Object LastWriteTime -Descending)) {
            if ($i -ge $keep -or ($days -gt 0 -and $z.LastWriteTime -lt $cut)) { Remove-Item -LiteralPath $z.FullName -Force -ErrorAction SilentlyContinue }
            $i++
        }
    }
}
function Start-StationSnapshot($dev) {
    if (-not $dev) { Set-SsStatus 'Select a station on the Devices tab first.' '#F9E2AF'; return }
    if ($script:SsJob) { Set-SsStatus 'Still pulling logs from the last station...' '#89B4FA'; return }
    $n = 0
    if (-not [int]::TryParse($txtSsCount.Text.Trim(), [ref]$n) -or $n -lt 1 -or $n -gt 10) { Set-SsStatus 'Logs to pull: 1 to 10 (per log type).' '#F38BA8'; return }
    if ($n -ne [int]$script:SnapshotConfig['StationLogs']) { $script:SnapshotConfig['StationLogs'] = $n; Save-AllConfig }
    $name = [string]$dev.Name
    $hostName = if ($name -match '^\d{1,3}(\.\d{1,3}){3}$') { $name } else { ($name -split '\.')[0] }
    $target = Get-DeviceTarget $dev
    $rl = Get-StationFindingRules
    $script:SsList.Clear(); $txtSsDetail.Clear(); $script:SsLast = $null
    $script:SsAll = @(); $script:SsShowAll = $false; $btnSsShowAll.Visibility = 'Collapsed'
    $txtSsTitle.Text = "Station snapshot - $hostName"
    try {
        $dir = Join-Path $script:SnapshotRoot 'Stations'
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $safe = $hostName -replace '[^A-Za-z0-9._-]', '_'
        $work = Join-Path $dir ('Station_{0}_{1}' -f $safe, (Get-Date).ToString('yyyyMMdd_HHmmss'))
        New-Item -ItemType Directory -Path $work -Force | Out-Null
        $cfg = @{
            Profiles = $script:StationProfiles
            Types    = $script:StationTypes
            Names    = $script:StationTypeNames
            Override = [string]$script:SsConfig['TypeOverride']
        }
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:StationSnapScript.ToString()).AddArgument([string]$target).AddArgument($hostName).AddArgument($n).AddArgument($work).AddArgument(@($rl.Rules)).AddArgument($script:EcsDir).AddArgument($cfg)
        $script:SsJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnSsRun.IsEnabled = $false
        $warn = if ($rl.Bad -gt 0) { "  ($($rl.Bad) entry(ies) in the findings list were skipped - check the file.)" } else { '' }
        if ($rl.Upgraded) { $warn += '  (the findings list was updated to the built-in version - the file it replaced is saved as a .bak)' }
        Set-SsStatus ("Working out which logs $hostName has, then pulling the newest $n of each... (large logs can take up to a minute){0}" -f $warn) '#89B4FA'
    } catch {
        $script:SsJob = $null
        $btnSsRun.IsEnabled = $true
        Set-SsStatus "Could not start: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-StationSnapshot {
    $job = $script:SsJob
    $script:SsJob = $null
    $btnSsRun.IsEnabled = $true
    $r = $null
    try     { $r = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { Set-SsStatus "Failed: $($_.Exception.Message)" '#F38BA8'; return }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $r) { Set-SsStatus 'The snapshot returned nothing.' '#F38BA8'; return }
    $script:SsLast = $r
    if ($r.Host) {
        $typeTag = ''
        if ($r.StationType -and $r.StationType -ne 'Unknown') { $typeTag = "  ($($r.StationType))" }
        $txtSsTitle.Text = "Station snapshot - $($r.Host)$typeTag"
    }
    if (-not $r.Ok) {
        if ($r.NotFound) {
            # nothing to pull on this PC: say so quietly, leave the list empty
            Set-SsStatus $r.Error '#6C7086'
            return
        }
        Set-SsStatus "Could not pull logs: $($r.Error)$(Get-RemoteHint $r.Error)" '#F38BA8'
        Add-HistoryEntry -ServiceName "Station snapshot: $($r.Host)" -Group 'Devices' -OldStatus '' -NewStatus 'Failed' -Note $r.Error
        return
    }
    $script:SsAll = @($r.Findings)
    $script:SsShowAll = $false
    Update-SsFindings
    $errs = @($r.Findings | Where-Object { $_.Severity -eq 'Error' }).Count
    $wrns = @($r.Findings | Where-Object { $_.Severity -eq 'Warning' }).Count
    $color = if ($errs -gt 0) { '#F38BA8' } elseif ($wrns -gt 0) { '#F9E2AF' } else { '#A6E3A1' }
    $more = ''
    if (@($script:SsAll).Count -gt 1) { $more = ('  Showing the main finding - the other {0} are behind Show All.' -f (@($script:SsAll).Count - 1)) }
    Set-SsStatus ("{0} error(s), {1} warning(s) in {2:N0} lines from {3} log type(s) ({4}). Saved at {5}.{6}" -f $errs, $wrns, $r.Lines, @($r.Sources).Count, $r.StationType, (Get-Date).ToString('HH:mm:ss'), $more) $color
    $detail = @(("Station:   {0}  ({1})" -f $r.Host, $r.StationType), ("Logs from: {0}" -f $r.Source), ("Snapshot:  {0}" -f $r.Zip), '')
    foreach ($pn in @($r.Probed)) { $detail += "  $pn" }
    $detail += ''
    foreach ($f in @($r.Files)) { $detail += ("  [{0}] {1}  ({2:N0} KB, written {3})" -f $f.Source, $f.Name, ($f.Size / 1KB), ([datetime]$f.Written).ToString('yyyy-MM-dd HH:mm')) }
    $txtSsDetail.Text = ($detail -join "`r`n")
    Add-HistoryEntry -ServiceName "Station snapshot: $($r.Host)" -Group 'Devices' -OldStatus '' -NewStatus 'Saved' -Note ("{0}, {1} error(s), {2} warning(s)" -f $r.StationType, $errs, $wrns)
    Remove-OldStationSnapshots
}

function Get-StationSnapText {
    $r = $script:SsLast
    if (-not $r -or -not $r.Ok) { return '' }
    $lines = @("Station snapshot - $($r.Host)  ($((Get-Date).ToString('yyyy-MM-dd HH:mm')))", "Logs from: $($r.Source)", "")
    foreach ($f in @($r.Findings)) {
        $tag = ''; if ($f.Source) { $tag = "[$($f.Source)] " }
        $lines += ("{0}[{1}] {2}  (x{3}, last {4})" -f $tag, $f.Severity, $f.Finding, $f.Times, $f.Last)
        $rep = Get-RepeatNote $f.First $f.Last $f.Times
        if ($rep) { $lines += "    Repeat rate: $rep" }
        if ($f.Fix) { $lines += "    What to try: $($f.Fix)" }
    }
    $lines += ""; $lines += "Snapshot file: $($r.Zip)"
    $lines -join "`r`n"
}

$btnDevSnapshot.Add_Click({
    $dev = $dgDevices.SelectedItem
    if (-not $dev) { $txtDevStatus.Text = 'Select a device first.'; return }
    $pnlRemote.Visibility = 'Collapsed'; $pnlDiscover.Visibility = 'Collapsed'
    $pnlStationSnap.Visibility = 'Visible'
    $txtSsCount.Text = [string]$script:SnapshotConfig['StationLogs']
    $script:SsDevice = $dev
    Start-StationSnapshot $dev
})
$btnSsRun.Add_Click({ Start-StationSnapshot $script:SsDevice })
$btnSsClose.Add_Click({ $pnlStationSnap.Visibility = 'Collapsed' })
$dgSsFindings.Add_SelectionChanged({
    $f = $dgSsFindings.SelectedItem
    if (-not $f) { return }
    $t = @("[$($f.Source)] $($f.Finding)", "Times: $($f.Times)   First: $($f.First)   Last: $($f.Last)")
    $rep = Get-RepeatNote $f.First $f.Last $f.Times
    if ($rep) { $t += "Repeat rate: $rep" }
    if ($f.Fix)    { $t += "What to try: $($f.Fix)" }
    if ($f.Sample) { $t += ''; $t += "Log line: $($f.Sample)" }
    $txtSsDetail.Text = $t -join "`r`n"
})
$btnSsShowAll.Add_Click({
    $script:SsShowAll = -not $script:SsShowAll
    Update-SsFindings
})
$btnSsCopy.Add_Click({
    $t = Get-StationSnapText
    if (-not $t) { Set-SsStatus 'Run a snapshot first.' '#F9E2AF'; return }
    try { [System.Windows.Clipboard]::SetText($t); Set-SsStatus 'Findings copied - paste them into the ticket.' '#A6E3A1' }
    catch { Set-SsStatus "Copy failed: $($_.Exception.Message)" '#F38BA8' }
})
$btnSsOpen.Add_Click({
    $r = $script:SsLast
    if ($r -and $r.Ok -and $r.Zip -and (Test-Path -LiteralPath $r.Zip)) { Start-Process explorer.exe -ArgumentList "/select,`"$($r.Zip)`"" }
    else {
        $dir = Join-Path $script:SnapshotRoot 'Stations'
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        Start-Process explorer.exe -ArgumentList "`"$dir`""
    }
})
$btnSsRules.Add_Click({
    [void](Get-StationFindingRules)      # creates the file with the example entry if it is missing
    Start-Process notepad.exe -ArgumentList "`"$($script:FindingsFile)`""
    Set-SsStatus 'Each entry: Match (text to look for), Finding (what to show), Severity (Error/Warning/Info), Fix (what to try), Regex (true/false), and optionally Source (Kiosk, POS or Prizes - blank means every log). Leave Version alone: when the dashboard is updated the list is rewritten and the file it replaced is kept as a .bak.' '#89B4FA'
})
# ------------------------------------------------------------
# DEVICES: click a device to expand its actions under the row
# The action buttons inside the expanded row run the same code the old bottom-bar buttons did.
# ------------------------------------------------------------
$dgDevices.AddHandler([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent, [System.Windows.RoutedEventHandler]{
    param($sender, $e)
    $btn = $e.OriginalSource
    if (-not ($btn -is [System.Windows.Controls.Button])) { return }
    $map = @{ 'Connect' = $btnDevConnect; 'Ping' = $btnDevPing; 'Services' = $btnDevServices; 'RemoteAdmin' = $btnDevRemoteAdmin; 'Snapshot' = $btnDevSnapshot; 'Software' = $btnDevSoftware; 'Remove' = $btnDevRemove }
    $target = $map[[string]$btn.Tag]
    if (-not $target) { return }
    $dgDevices.SelectedItem = $btn.DataContext
    $target.RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
    $e.Handled = $true
})
# Clicking the row that is already open closes it again (clicks inside the expanded area are left alone)
$dgDevices.Add_PreviewMouseLeftButtonDown({
    $d = $_.OriginalSource
    $row = $null
    while ($d) {
        if ($d -is [System.Windows.Controls.Primitives.DataGridDetailsPresenter]) { return }
        if ($d -is [System.Windows.Controls.DataGridRow]) { $row = $d; break }
        if ($d -is [System.Windows.Media.Visual]) { $d = [System.Windows.Media.VisualTreeHelper]::GetParent($d) }
        else { $d = [System.Windows.LogicalTreeHelper]::GetParent($d) }
    }
    if ($row -and $row.IsSelected) {
        $dgDevices.SelectedItem = $null
        $_.Handled = $true
    }
})
$txtSwRoot.Text = [string]$script:SoftwareConfig['StationRoot']
# ------------------------------------------------------------
# DEVICE CHECK INTERVAL
# ------------------------------------------------------------
function Initialize-DeviceIntervalUi {
    $txtDevEvery.Text     = [string]$script:DeviceSecs
}
function Apply-DeviceInterval {
    $v = 0
    if (-not [int]::TryParse($txtDevEvery.Text.Trim(), [ref]$v) -or $v -lt 30 -or $v -gt 3600) {
        $txtDevStatus.Text = 'Device check must be 30 to 3600 seconds.'
        $txtDevEvery.Text  = [string]$script:DeviceSecs
        return
    }
    if ($v -eq $script:DeviceSecs) { return }
    $script:DeviceSecs      = $v
    $script:DeviceCountdown = $v
    Save-AllConfig
    $txtDevStatus.Text = "Devices are now checked every $(Format-Countdown $v)."
}
$txtDevEvery.Add_KeyDown({ if ($_.Key -eq 'Return') { Apply-DeviceInterval } })
$txtDevEvery.Add_LostFocus({ Apply-DeviceInterval })
# ------------------------------------------------------------
# SQL TAB (backups, file sizes, database version) - read-only
# ------------------------------------------------------------
$script:SqlScript = {
    param($sqlServer, $knownDb)
    $o = [ordered]@{
        Ok = $false; Error = ''; Notes = @()
        ServerName = ''; Edition = ''; ProductVersion = ''; Level = ''; UpdateLevel = ''; Friendly = ''; StartTime = $null
        Database = ''; DbVersion = ''; DbFull = ''; DbInfo = ''
        Recovery = ''; LogReuseWait = ''
        Files = @(); DataMB = 0.0; DataUsedMB = 0.0; LogMB = 0.0; LogUsedMB = 0.0
        BkFull = $null; BkDiff = $null; BkLog = $null; LastPath = ''; DefaultPath = ''
    }
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function New-Conn([string]$db) {
        $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
        $b['Data Source']            = $sqlServer
        $b['Initial Catalog']        = $db
        $b['Integrated Security']    = $true
        $b['TrustServerCertificate'] = $true
        $b['Connect Timeout']        = 5
        $b['Application Name']       = 'EMBED Services Dashboard'
        New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
    }
    function Get-Rows($conn, [string]$sql, [hashtable]$prm) {
        $cmd = $conn.CreateCommand(); $cmd.CommandTimeout = 20; $cmd.CommandText = $sql
        if ($prm) { foreach ($k in $prm.Keys) { [void]$cmd.Parameters.AddWithValue($k, $prm[$k]) } }
        $dt = New-Object System.Data.DataTable
        $dt.Load($cmd.ExecuteReader())
        foreach ($r in $dt.Rows) {
            $h = [ordered]@{}
            foreach ($c in $dt.Columns) { $v = $r[$c]; if ($v -is [DBNull]) { $v = $null }; $h[$c.ColumnName] = $v }
            [PSCustomObject]$h
        }
    }
    $propSql = "SELECT TOP 1 QUOTENAME(SCHEMA_NAME(t.schema_id)) + '.' + QUOTENAME(t.name) AS T FROM sys.tables t " +
               "WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Property_Id') " +
               "AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Descriptor') " +
               "AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'Value')"
    $cn = $null
    try {
        $cn = New-Conn 'master'
        $cn.Open()
        # SQL Server
        $s = @(Get-Rows $cn "SELECT CAST(@@SERVERNAME AS nvarchar(256)) AS ServerName, CAST(SERVERPROPERTY('Edition') AS nvarchar(256)) AS Edition, CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64)) AS PV, CAST(SERVERPROPERTY('ProductLevel') AS nvarchar(64)) AS PL, CAST(SERVERPROPERTY('ProductUpdateLevel') AS nvarchar(64)) AS PU" $null)[0]
        $o.ServerName = [string]$s.ServerName; $o.Edition = [string]$s.Edition
        $o.ProductVersion = [string]$s.PV; $o.Level = [string]$s.PL; $o.UpdateLevel = [string]$s.PU
        if ($o.ProductVersion -match '^(\d+)\.(\d+)') {
            $maj = [int]$Matches[1]; $min = [int]$Matches[2]
            $yr = switch ($maj) { 17 {'2025'} 16 {'2022'} 15 {'2019'} 14 {'2017'} 13 {'2016'} 12 {'2014'} 11 {'2012'} 10 { if ($min -ge 50) {'2008 R2'} else {'2008'} } default {''} }
            $o.Friendly = ("SQL Server $yr").Trim()
        }
        try { $o.StartTime = (@(Get-Rows $cn 'SELECT sqlserver_start_time AS T FROM sys.dm_os_sys_info' $null)[0]).T }
        catch { $o.Notes += 'Uptime needs VIEW SERVER STATE permission.' }

        # Default backup folder
        try { $o.DefaultPath = [string](@(Get-Rows $cn "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(512)) AS P" $null)[0]).P } catch {}
        if (-not $o.DefaultPath) {
            try {
                $rr = @(Get-Rows $cn "EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE', N'Software\Microsoft\MSSQLServer\MSSQLServer', N'BackupDirectory'" $null)
                if ($rr.Count -gt 0) { $o.DefaultPath = [string]$rr[0].Data }
            } catch {}
        }

        # Which database is EMBED's? Use the one the version badge found, otherwise look for the properties table
        $dbs = @(Get-Rows $cn 'SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0 ORDER BY name' $null | ForEach-Object { [string]$_.name })
        $order = @(); if ($knownDb -and ($dbs -contains $knownDb)) { $order += $knownDb }; $order += @($dbs | Where-Object { $_ -ne $knownDb })
        foreach ($db in $order) {
            $c = New-Conn $db
            try {
                $c.Open()
                $t = @(Get-Rows $c $propSql $null)
                if ($t.Count -eq 0 -or -not $t[0].T) { continue }
                $vals = @(Get-Rows $c ("SELECT CAST(Property_Id AS nvarchar(20)) AS Id, CAST(Descriptor AS nvarchar(400)) AS D, CAST(Value AS nvarchar(400)) AS V FROM $($t[0].T) " +
                          "WHERE Property_Id IN (22608, 22609, 22610) OR Descriptor IN ('Database Version', 'Database Full Version', 'Database Informational Version')") $null)
                if ($vals.Count -eq 0) { continue }
                $o.Database = $db
                foreach ($v in $vals) {
                    $val = ([string]$v.V).Trim(); $d = ([string]$v.D).Trim()
                    if     ($v.Id -eq '22608' -or $d -eq 'Database Version')               { $o.DbVersion = $val }
                    elseif ($v.Id -eq '22609' -or $d -eq 'Database Full Version')          { $o.DbFull    = $val }
                    elseif ($v.Id -eq '22610' -or $d -eq 'Database Informational Version') { $o.DbInfo    = $val }
                }
                # Files (size + space used) - must run inside the database
                foreach ($f in @(Get-Rows $c "SELECT type_desc AS FileType, name AS Name, physical_name AS Path, CAST(size AS bigint) * 8 / 1024.0 AS SizeMB, CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint) * 8 / 1024.0 AS UsedMB FROM sys.database_files" $null)) {
                    $o.Files += $f
                    $sz = [double]$f.SizeMB; $us = 0.0; if ($null -ne $f.UsedMB) { $us = [double]$f.UsedMB }
                    if ($f.FileType -eq 'LOG') { $o.LogMB += $sz; $o.LogUsedMB += $us }
                    elseif ($f.FileType -eq 'ROWS') { $o.DataMB += $sz; $o.DataUsedMB += $us }
                }
                break
            } catch {
                # no access / not EMBED - try the next database
            } finally { $c.Dispose() }
        }
        if (-not $o.Database) { $o.Notes += 'EMBED database not found (no Database Version property in any database).' }
        else {
            $d = @(Get-Rows $cn 'SELECT recovery_model_desc AS R, log_reuse_wait_desc AS W FROM sys.databases WHERE name = @n' @{ '@n' = $o.Database })[0]
            $o.Recovery = [string]$d.R; $o.LogReuseWait = [string]$d.W
            # Backup history from msdb
            try {
                foreach ($type in 'D', 'I', 'L') {
                    $b = @(Get-Rows $cn ("SELECT TOP 1 b.backup_finish_date AS Finished, b.backup_size / 1048576.0 AS SizeMB, b.is_copy_only AS CopyOnly, mf.physical_device_name AS Device, mf.device_type AS DevType " +
                           "FROM msdb.dbo.backupset b JOIN msdb.dbo.backupmediafamily mf ON mf.media_set_id = b.media_set_id " +
                           "WHERE b.database_name = @n AND b.type = @t ORDER BY b.backup_finish_date DESC") @{ '@n' = $o.Database; '@t' = $type })
                    $val = $null; if ($b.Count -gt 0) { $val = $b[0] }
                    switch ($type) { 'D' { $o.BkFull = $val } 'I' { $o.BkDiff = $val } 'L' { $o.BkLog = $val } }
                }
                $latest = @($o.BkFull, $o.BkDiff, $o.BkLog) | Where-Object { $_ } | Sort-Object { $_.Finished } -Descending | Select-Object -First 1
                if ($latest) { $o.LastPath = [string]$latest.Device }
            } catch { $o.Notes += "Backup history could not be read: $(Get-Deepest $_)" }
        }
        $o.Ok = $true
    } catch {
        $o.Error = Get-Deepest $_
    } finally { if ($cn) { $cn.Dispose() } }
    [PSCustomObject]$o
}
$script:SqlMaintenanceScript = {
    param($sqlServer, [string]$logicalLogName, [int]$shrinkTargetMb, [int]$growthMb, [string]$backupDirectory)
    $backupPath = $backupDirectory.TrimEnd('\') + '\ECS7_Log.trn'
    $escapedLogicalLogName = $logicalLogName.Replace("'", "''")
    $quotedLogicalLogName = '[' + $logicalLogName.Replace(']', ']]') + ']'
    $o = [ordered]@{
        Ok = $false; Stage = 'Connect'; Error = ''; BackupPath = $backupPath; LogicalLogName = $logicalLogName; ShrinkTargetMB = $shrinkTargetMb; GrowthMB = $growthMb
        BackupCompleted = $false; ShrinkCompleted = $false; GrowthConfigured = $false
        ShrinkTargetReached = $false; SizeMB = 0.0; LogReuseWait = ''
    }
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function New-Conn([string]$db) {
        $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
        $b['Data Source']            = $sqlServer
        $b['Initial Catalog']        = $db
        $b['Integrated Security']    = $true
        $b['TrustServerCertificate'] = $true
        $b['Connect Timeout']        = 10
        $b['Application Name']       = 'EMBED Services Dashboard'
        New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
    }
    function Invoke-NonQuery($conn, [string]$sql) {
        $cmd = $conn.CreateCommand()
        try {
            $cmd.CommandTimeout = 1800
            $cmd.CommandText = $sql
            [void]$cmd.ExecuteNonQuery()
        } finally { $cmd.Dispose() }
    }
    $cn = $null
    try {
        $cn = New-Conn 'master'
        $cn.Open()

        $o.Stage = 'Preflight'
        $cmd = $cn.CreateCommand()
        $reader = $null
        try {
            $cmd.CommandTimeout = 15
            $cmd.CommandText = 'SELECT state_desc, recovery_model_desc FROM sys.databases WHERE name = @databaseName'
            [void]$cmd.Parameters.AddWithValue('@databaseName', 'ECS7')
            $reader = $cmd.ExecuteReader()
            if (-not $reader.Read()) { throw 'Database ECS7 was not found on the configured SQL Server.' }
            $databaseState = [string]$reader['state_desc']
            $recoveryModel = [string]$reader['recovery_model_desc']
        } finally {
            if ($reader) { $reader.Dispose() }
            $cmd.Dispose()
        }
        if ($databaseState -ne 'ONLINE') { throw "Database ECS7 is $databaseState, not ONLINE." }
        if ($recoveryModel -eq 'SIMPLE') { throw 'ECS7 uses SIMPLE recovery; SQL Server cannot take the requested transaction-log backup.' }

        $cmd = $cn.CreateCommand()
        try {
            $cmd.CommandTimeout = 15
            $cmd.CommandText = "USE [ECS7]; SELECT COUNT(*) FROM sys.database_files WHERE name = @fileName AND type_desc = 'LOG'"
            [void]$cmd.Parameters.AddWithValue('@fileName', $logicalLogName)
            if ([int]$cmd.ExecuteScalar() -lt 1) { throw "Logical log file '$logicalLogName' was not found in database ECS7." }
        } finally { $cmd.Dispose() }

        $o.Stage = 'Log backup'
        $escapedBackupPath = $backupPath.Replace("'", "''")
        Invoke-NonQuery $cn "BACKUP LOG [ECS7] TO DISK = N'$escapedBackupPath';"
        $o.BackupCompleted = $true

        # The active log can sit at the end of the file; extra backup + shrink passes let it wrap back so the file can shrink.
        $o.Stage = 'Shrink'
        for ($pass = 1; $pass -le 6; $pass++) {
            Invoke-NonQuery $cn ("DBCC SHRINKFILE (N'{0}', {1});" -f $escapedLogicalLogName, $shrinkTargetMb)
            $cmd = $cn.CreateCommand()
            try {
                $cmd.CommandTimeout = 15
                $cmd.CommandText = "SELECT CAST(size AS bigint) FROM sys.database_files WHERE name = @fileName AND type_desc = 'LOG'"
                [void]$cmd.Parameters.AddWithValue('@fileName', $logicalLogName)
                $currentPages = [long]$cmd.ExecuteScalar()
            } finally { $cmd.Dispose() }
            if ($currentPages -le ($shrinkTargetMb * 128) -or $pass -eq 6) { break }
            Invoke-NonQuery $cn 'CHECKPOINT;'
            Invoke-NonQuery $cn "BACKUP LOG [ECS7] TO DISK = N'$escapedBackupPath';"
        }
        $o.ShrinkCompleted = $true

        $o.Stage = 'Growth settings'
        Invoke-NonQuery $cn ("ALTER DATABASE [ECS7] MODIFY FILE (NAME = {0}, FILEGROWTH = {1}MB, MAXSIZE = 10240MB);" -f $quotedLogicalLogName, $growthMb)
        $o.GrowthConfigured = $true

        $o.Stage = 'Verification'
        $cmd = $cn.CreateCommand()
        $reader = $null
        try {
            $cmd.CommandTimeout = 15
            $cmd.CommandText = @'
USE [ECS7];
SELECT CAST(f.size AS bigint) AS SizePages, CAST(f.growth AS bigint) AS GrowthPages,
       CAST(f.max_size AS bigint) AS MaxSizePages, f.is_percent_growth,
       d.log_reuse_wait_desc AS LogReuseWait
FROM sys.database_files f
CROSS JOIN sys.databases d
WHERE f.name = @fileName AND f.type_desc = 'LOG' AND d.name = N'ECS7'
'@
            [void]$cmd.Parameters.AddWithValue('@fileName', $logicalLogName)
            $reader = $cmd.ExecuteReader()
            if (-not $reader.Read()) { throw "Could not find $logicalLogName while verifying the final file settings." }
            $sizePages = [long]$reader['SizePages']
            $growthPages = [long]$reader['GrowthPages']
            $maxSizePages = [long]$reader['MaxSizePages']
            $isPercentGrowth = [bool]$reader['is_percent_growth']
            $o.LogReuseWait = [string]$reader['LogReuseWait']
        } finally {
            if ($reader) { $reader.Dispose() }
            $cmd.Dispose()
        }
        $o.SizeMB = [Math]::Round($sizePages / 128.0, 1)
        $o.ShrinkTargetReached = ($sizePages -le ($shrinkTargetMb * 128))
        if ($isPercentGrowth -or $growthPages -ne ($growthMb * 128) -or $maxSizePages -ne 1310720) {
            throw "The final file growth settings do not match the requested $growthMb MB growth and 10,240 MB maximum."
        }
        $o.Ok = $true
    } catch {
        $o.Error = " $($o.Stage) failed: $(Get-Deepest $_)".Trim()
    } finally { if ($cn) { $cn.Dispose() } }
    [PSCustomObject]$o
}
function Start-SqlCheck {
    if ($script:SqlJob -or $script:SqlMaintenanceJob) { return }
    $script:LastSqlCheck = Get-Date
    $known = ''
    if ($script:DbVer -and $script:DbVer.Ok -and $script:DbVer.PSObject.Properties['Database']) { $known = [string]$script:DbVer.Database }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:SqlScript.ToString()).AddArgument([string]$script:GuruSqlServer).AddArgument($known)
        $script:SqlJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnSqlRefresh.IsEnabled = $false
        Set-SqlStatus "Reading SQL Server $($script:GuruSqlServer)..." '#89B4FA'
    } catch {
        $script:SqlJob = $null
        $btnSqlRefresh.IsEnabled = $true
        Set-SqlStatus "Could not start the SQL check: $($_.Exception.Message)" '#F38BA8'
    }
}
function Set-SqlMaintenanceStatus([string]$text, [string]$hex) {
    $txtSqlMaintenanceStatus.Text = $text
    $txtSqlMaintenanceStatus.Foreground = ColorBrush $hex
}
function Start-SqlMaintenance {
    if ($script:SqlMaintenanceJob) { return }
    if ($script:SqlJob) {
        Set-SqlMaintenanceStatus 'Wait for the current SQL refresh to finish.' '#F9E2AF'
        return
    }
    $directory = ([string]$script:SqlMaintenanceConfig['BackupDirectory']).TrimEnd('\')
    $logName = [string]$script:SqlMaintenanceConfig['LogicalLogName']
    $target = [int]$script:SqlMaintenanceConfig['ShrinkTargetMB']
    $growth = [int]$script:SqlMaintenanceConfig['GrowthMB']
    if (-not $script:SqlInfo -or -not $script:SqlInfo.Ok) {
        Set-SqlMaintenanceStatus 'Refresh the SQL tab before running log maintenance.' '#F9E2AF'
        return
    }
    $backupPath = "$directory\ECS7_Log.trn"
    $confirmText = "Back up and shrink ECS7 log file '$logName' on SQL Server $($script:GuruSqlServer)?`r`n`r`nBackup: $backupPath`r`nShrink target: $target MB`r`nGrowth: $growth MB; maximum: 10,240 MB`r`n`r`nThe backup path is on the SQL Server host, and its SQL Server service account must be able to write there. An existing backup file at that path will have another backup set appended. This operation modifies the database. Continue?"
    $answer = [System.Windows.MessageBox]::Show($confirmText, 'Confirm ECS7 log maintenance', 'YesNo', 'Warning')
    if ($answer -ne 'Yes') { return }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:SqlMaintenanceScript.ToString()).AddArgument([string]$script:GuruSqlServer).AddArgument($logName).AddArgument($target).AddArgument($growth).AddArgument($directory)
        $script:SqlMaintenanceJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnSqlMaintenance.IsEnabled = $false
        $btnSqlRefresh.IsEnabled = $false
        Set-SqlMaintenanceStatus "Running backup, shrink, and file-setting verification on $($script:GuruSqlServer)..." '#89B4FA'
    } catch {
        $script:SqlMaintenanceJob = $null
        $btnSqlMaintenance.IsEnabled = $true
        $btnSqlRefresh.IsEnabled = $true
        Set-SqlMaintenanceStatus "Could not start log maintenance: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-SqlMaintenance {
    $job = $script:SqlMaintenanceJob
    $script:SqlMaintenanceJob = $null
    $btnSqlMaintenance.IsEnabled = $true
    $btnSqlRefresh.IsEnabled = $true
    $r = $null
    try     { $r = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $r = [PSCustomObject]@{ Ok = $false; BackupCompleted = $false; Error = $_.Exception.Message } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $r) { $r = [PSCustomObject]@{ Ok = $false; BackupCompleted = $false; Error = 'The maintenance job returned no result.' } }
    if (-not $r.Ok) {
        $prefix = if ($r.BackupCompleted) { 'Log backup succeeded, but' } else { 'Log maintenance stopped before a successful backup:' }
        Set-SqlMaintenanceStatus "$prefix $($r.Error)" '#F38BA8'
        return
    }
    $when = (Get-Date).ToString('HH:mm:ss')
    if ($r.ShrinkTargetReached) {
        Set-SqlMaintenanceStatus "Completed at $when. $($r.LogicalLogName) is $($r.SizeMB) MB; $($r.ShrinkTargetMB) MB target, $($r.GrowthMB) MB growth, and 10,240 MB maximum verified." '#A6E3A1'
    } else {
        Set-SqlMaintenanceStatus "Backup and file settings verified at $when, but $($r.LogicalLogName) remains $($r.SizeMB) MB ($($r.ShrinkTargetMB) MB target not reached). Log reuse wait: $($r.LogReuseWait)." '#F9E2AF'
    }
    Start-SqlCheck
}
function Set-SqlStatus([string]$text, [string]$hex) { $txtSqlStatus.Text = $text; $txtSqlStatus.Foreground = ColorBrush $hex }
function Format-Size([double]$mb) { if ($mb -ge 1024) { '{0:N1} GB' -f ($mb / 1024) } else { '{0:N0} MB' -f $mb } }


# Minutes since the last FULL backup, from what the SQL tab already read. -1 = no full backup on record.
function Get-LastFullBackupAge {
    $r = $script:SqlInfo
    if (-not $r -or -not $r.Ok) { return -1 }
    if (-not $r.BkFull -or -not $r.BkFull.Finished) { return -1 }
    return [int]((Get-Date) - [datetime]$r.BkFull.Finished).TotalMinutes
}
function Format-Age($when) {
    if (-not $when) { return '' }
    $ts = (Get-Date) - [datetime]$when
    if ($ts.TotalMinutes -lt 1) { return 'just now' }
    if ($ts.TotalHours   -lt 1) { return ('{0} min ago' -f [int]$ts.TotalMinutes) }
    if ($ts.TotalDays    -lt 1) { return ('{0}h {1}m ago' -f $ts.Hours, $ts.Minutes) }
    return ('{0}d {1}h ago' -f $ts.Days, $ts.Hours)
}
# Text for one backup row, plus the colour of its dot
function Get-BackupLine($bk, [string]$kind, [string]$recovery) {
    if (-not $bk) {
        switch ($kind) {
            'Full' { return @('No full backup on record', '#F38BA8') }
            'Diff' { return @('None on record', '#6C7086') }
            'Log'  {
                if ($recovery -eq 'SIMPLE') { return @('Not used (Simple recovery)', '#6C7086') }
                return @("None on record - the log keeps growing until a log backup runs ($recovery recovery)", '#F38BA8')
            }
        }
    }
    $when = [datetime]$bk.Finished
    $age  = ((Get-Date) - $when).TotalDays
    $txt  = '{0}  ({1})  ·  {2}' -f $when.ToString('yyyy-MM-dd HH:mm'), (Format-Age $when), (Format-Size ([double]$bk.SizeMB))
    if ($bk.CopyOnly) { $txt += '  ·  copy-only' }
    $color = '#A6E3A1'
    switch ($kind) {
        'Full' { if ($age -gt $script:BackupRedDays) { $color = '#F38BA8' } elseif ($age -gt $script:BackupWarnDays) { $color = '#F9E2AF' } }
        'Diff' { $color = '#89B4FA' }
        'Log'  { if ($recovery -eq 'SIMPLE') { $color = '#6C7086' } elseif ($age -gt 1) { $color = '#F9E2AF' } }
    }
    return @($txt, $color)
}
# Turn a path as SQL sees it into one this PC can open
function Get-OpenablePath([string]$p) {
    if (-not $p) { return '' }
    if ($p -like '\\*') { return $p }
    if ($p -notmatch '^[A-Za-z]:\\') { return '' }                     # e.g. a backup-software device name
    $sqlHost = ($script:GuruSqlServer -split '[\\,]')[0]
    if ($sqlHost -in @('localhost', '.', '(local)', '127.0.0.1', '') -or $sqlHost -ieq $env:COMPUTERNAME) { return $p }
    return '\\' + $sqlHost + '\' + $p.Substring(0, 1) + '$' + $p.Substring(2)
}
function Open-SqlFolder([string]$p, [bool]$IsFile) {
    $open = Get-OpenablePath $p
    if (-not $open) { Set-SqlStatus "That location can't be opened from here: $p" '#F9E2AF'; return }
    if ($IsFile) {
        if (Test-Path -LiteralPath $open) { Start-Process explorer.exe -ArgumentList "/select,`"$open`""; return }
        $open = Split-Path $open -Parent
    }
    if (Test-Path -LiteralPath $open) { Start-Process explorer.exe -ArgumentList "`"$open`"" }
    else { Set-SqlStatus "Folder not reachable from this PC: $open" '#F9E2AF' }
}
function Complete-SqlCheck {
    $job = $script:SqlJob
    $script:SqlJob = $null
    $btnSqlRefresh.IsEnabled = $true
    $r = $null
    try     { $r = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $r = [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $r) { $r = [PSCustomObject]@{ Ok = $false; Error = 'The SQL check returned nothing.' } }
    $script:SqlInfo = $r
    $when = (Get-Date).ToString('HH:mm:ss')
    if (-not $r.Ok) { Set-SqlStatus "Could not read SQL Server $($script:GuruSqlServer) at ${when}: $($r.Error)" '#F38BA8'; return }

    # Version
    $full = $r.DbFull; if (-not $full) { $full = $r.DbVersion }; if (-not $full) { $full = 'Not found' }
    $txtSqlDbFull.Text = $full
    $sub = @()
    if ($r.DbVersion) { $sub += "Version $($r.DbVersion)" }
    if ($r.DbInfo)    { $sub += "Informational $($r.DbInfo)" }
    if ($r.Database)  { $sub += "Database $($r.Database)" }
    $txtSqlDbSub.Text = $sub -join '   ·   '

    # Backups
    foreach ($pair in @(@($r.BkFull, 'Full', $txtBkFull, $dotBkFull), @($r.BkDiff, 'Diff', $txtBkDiff, $dotBkDiff), @($r.BkLog, 'Log', $txtBkLog, $dotBkLog))) {
        $line = Get-BackupLine $pair[0] $pair[1] $r.Recovery
        $pair[2].Text = $line[0]
        $pair[3].Fill = ColorBrush $line[1]
    }
    if ($r.LastPath) {
        $txtBkPath.Text = $r.LastPath
        if (-not (Get-OpenablePath $r.LastPath)) { $txtBkPath.Text += '   (made by backup software, not a file path)' }
    } else { $txtBkPath.Text = 'No backups on record' }
    $txtBkDefault.Text = if ($r.DefaultPath) { $r.DefaultPath } else { 'Unknown (needs SQL 2019+ or sysadmin rights to read)' }
    $btnBkOpenLast.IsEnabled    = [bool](Get-OpenablePath $r.LastPath)
    $btnBkOpenDefault.IsEnabled = [bool](Get-OpenablePath $r.DefaultPath)

    # Files
    $txtSqlLogSize.Text  = if ($r.Database) { Format-Size $r.LogMB } else { '—' }
    $txtSqlDataSize.Text = if ($r.Database) { Format-Size $r.DataMB } else { '—' }
    $txtSqlLogUsed.Text  = if ($r.LogMB -gt 0) { '{0} used ({1:N0}%)' -f (Format-Size $r.LogUsedMB), ($r.LogUsedMB / $r.LogMB * 100) } else { '' }
    $txtSqlDataUsed.Text = if ($r.DataMB -gt 0) { '{0} used ({1:N0}%)' -f (Format-Size $r.DataUsedMB), ($r.DataUsedMB / $r.DataMB * 100) } else { '' }
    $txtSqlRecovery.Text = if ($r.Recovery) { $r.Recovery.Substring(0,1) + $r.Recovery.Substring(1).ToLower() } else { '—' }
    $txtSqlLogWait.Text  = if ($r.LogReuseWait) { "Log waiting on: $($r.LogReuseWait)" } else { '' }
    $txtSqlFiles.Text    = (@($r.Files) | ForEach-Object { '{0,-5} {1,10}  {2}' -f ($(if ($_.FileType -eq 'ROWS') { 'DATA' } else { $_.FileType })), (Format-Size ([double]$_.SizeMB)), $_.Path }) -join "`r`n"
    $warn = @()
    if ($r.Recovery -and $r.Recovery -ne 'SIMPLE' -and -not $r.BkLog) { $warn += "⚠ $($r.Recovery) recovery with no log backups - the log file will keep growing. Set up log backups or switch to Simple recovery." }
    if ($r.DataMB -gt 0 -and $r.LogMB -gt $r.DataMB) { $warn += '⚠ The log file is bigger than the data file.' }
    if ($r.Edition -like 'Express*' -and $r.DataMB -ge 8192) { $warn += ('⚠ Data file is {0} - SQL Express stops at 10 GB.' -f (Format-Size $r.DataMB)) }
    $txtSqlFileWarn.Text = $warn -join "`r`n"
    $txtSqlFileWarn.Visibility = if ($warn.Count -gt 0) { 'Visible' } else { 'Collapsed' }

    # SQL Server
    $txtSqlEdition.Text = ("{0}  {1}" -f $r.Friendly, $r.Edition).Trim()
    $txtSqlBuild.Text   = ((@($r.ProductVersion, $r.Level, $r.UpdateLevel) | Where-Object { $_ }) -join ' · ') + "   ($($r.ServerName))"
    $txtSqlUptime.Text  = if ($r.StartTime) { 'Running since {0}  ({1})' -f ([datetime]$r.StartTime).ToString('yyyy-MM-dd HH:mm'), ((Format-Age $r.StartTime) -replace ' ago$', '') } else { '' }

    $msg = "Read from $($script:GuruSqlServer) at $when."
    if (@($r.Notes).Count -gt 0) { $msg += '  ' + (@($r.Notes) -join '  '); Set-SqlStatus $msg '#F9E2AF' } else { Set-SqlStatus $msg '#A6E3A1' }
}
function Get-SqlTabText {
    $r = $script:SqlInfo
    if (-not $r) { return 'SQL: not checked yet' }
    if (-not $r.Ok) { return "SQL: could not read $($script:GuruSqlServer) - $($r.Error)" }
    @(
        "Server:                $env:COMPUTERNAME",
        "Database:              $($r.Database) on $($script:GuruSqlServer)",
        "Database full version: $($txtSqlDbFull.Text)",
        "Last full backup:      $($txtBkFull.Text)",
        "Last differential:     $($txtBkDiff.Text)",
        "Last log backup:       $($txtBkLog.Text)",
        "Last backup saved to:  $($r.LastPath)",
        "Default backup folder: $($txtBkDefault.Text)",
        "Log file:              $($txtSqlLogSize.Text)  $($txtSqlLogUsed.Text)",
        "Data file:             $($txtSqlDataSize.Text)  $($txtSqlDataUsed.Text)",
        "Recovery model:        $($txtSqlRecovery.Text)",
        "SQL Server:            $($txtSqlEdition.Text)  $($txtSqlBuild.Text)"
    ) -join "`r`n"
}
$btnSqlRefresh.Add_Click({ Start-SqlCheck })
$btnSqlMaintenance.Add_Click({ Start-SqlMaintenance })
$btnSqlCopy.Add_Click({
    try { [System.Windows.Clipboard]::SetText((Get-SqlTabText)); Set-SqlStatus 'SQL details copied to clipboard.' '#A6E3A1' }
    catch { Set-SqlStatus "Copy failed: $($_.Exception.Message)" '#F38BA8' }
})
$btnBkOpenLast.Add_Click({    if ($script:SqlInfo) { Open-SqlFolder ([string]$script:SqlInfo.LastPath) $true } })
$btnBkOpenDefault.Add_Click({ if ($script:SqlInfo) { Open-SqlFolder ([string]$script:SqlInfo.DefaultPath) $false } })
$MainTabs.Add_SelectionChanged({
    # only react to the main tabs (inner tab controls and grids raise this event too)
    if ($_.OriginalSource -ne $MainTabs) { return }
    if ($tabSql.IsSelected -and -not $script:SqlJob -and ((Get-Date) - $script:LastSqlCheck).TotalSeconds -ge 60) { Start-SqlCheck }
    if ($tabReaders.IsSelected -and -not $script:ReaderJob -and ((Get-Date) - $script:LastReaderLoad).TotalSeconds -ge 60) { Start-ReaderLoad }
    if ($tabLogs.IsSelected -and $script:LastLogScan -eq [datetime]::MinValue -and -not $script:LogJob) { Start-LogScan }
})
# ------------------------------------------------------------
# EMBED PROGRAM LOGS
# ------------------------------------------------------------
$script:LogJob = $null
$script:LastLogScan = [datetime]::MinValue
$script:LogGroups = @()
$script:LogScript = {
    param([string]$mode, [string]$root, [string]$path)
    try {
        if ($mode -eq 'Scan') {
            if (-not (Test-Path -LiteralPath $root -PathType Container)) {
                return [PSCustomObject]@{ Ok = $false; Error = "Log folder not found: $root"; Files = @() }
            }
            $rootPrefix = $root.TrimEnd('\') + '\'
            $cutoff = (Get-Date).AddDays(-5)
            $files = @(Get-ChildItem -LiteralPath $root -File -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.LastWriteTime -ge $cutoff -and $_.Name -match '(?i)\.(log|txt|err|out|trace|csv)(\.\d+)*$' } |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1000 | ForEach-Object {
                    [PSCustomObject]@{
                        Name = $_.Name
                        FullName = $_.FullName
                        RelativePath = $_.FullName.Substring($rootPrefix.Length)
                        LastWriteTime = $_.LastWriteTime
                        LengthMB = [Math]::Round($_.Length / 1MB, 1)
                    }
                })
            return [PSCustomObject]@{ Ok = $true; Files = $files }
        }

        $lines = @(Get-Content -LiteralPath $path -Tail 5000 -ErrorAction Stop)
        return [PSCustomObject]@{
            Ok = $true; Path = $path; Text = [string]::Join([Environment]::NewLine, [string[]]$lines)
            LineCount = $lines.Count; Truncated = ($lines.Count -ge 5000)
        }
    } catch {
        return [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message; Path = $path }
    }
}
$script:LogGroupDefs = @(
    [PSCustomObject]@{ Label = 'ECSGenService'; Name = 'ECSGenService'; Pattern = '(?i)ecsgen' }
    [PSCustomObject]@{ Label = 'EMBED API'; Name = 'EMBED API'; Pattern = '(?i)embed.?api' }
    [PSCustomObject]@{ Label = 'ECS Reports'; Name = 'ECS Reports'; Pattern = '(?i)ecs.?reports|reports.?service' }
    [PSCustomObject]@{ Label = 'GURU Server'; Name = 'GURU Server'; Pattern = '(?i)guru[\s._-]*server' }
    [PSCustomObject]@{ Label = 'KIOSK Service'; Name = 'KIOSK_SERVICE'; Pattern = '(?i)kiosk.{0,20}service|service.{0,20}kiosk' }
    [PSCustomObject]@{ Label = 'KIOSK'; Name = 'KIOSK'; Pattern = '(?i)kiosk' }
    [PSCustomObject]@{ Label = 'SALES'; Name = 'SALES'; Pattern = '(?i)sales' }
    [PSCustomObject]@{ Label = 'POS'; Name = 'POS'; Pattern = '' }
    [PSCustomObject]@{ Label = 'PRIZES'; Name = 'PRIZES'; Pattern = '(?i)priz' }
    [PSCustomObject]@{ Label = 'EPG'; Name = 'EPG'; Pattern = '(?i)epg' }
    [PSCustomObject]@{ Label = 'Other'; Name = 'Other'; Pattern = '' }
)
function Initialize-LogTabs {
    $LogProgramTabs.Items.Clear()
    $script:LogGroups = @()
    foreach ($definition in $script:LogGroupDefs) {
        $group = [PSCustomObject]@{
            Label = $definition.Label; Name = $definition.Name; Pattern = $definition.Pattern
            Files = (New-Object System.Collections.ObjectModel.ObservableCollection[PSObject])
            Tab = $null; List = $null; Viewer = $null; PathText = $null; Content = ''; Lines = @()
        }
        $tab = New-Object Windows.Controls.TabItem
        $tab.Header = $group.Label
        $tab.Style = $window.FindResource('SubTabItem')
        $tab.Tag = $group

        $grid = New-Object Windows.Controls.Grid
        $grid.Background = ColorBrush '#1E1E2E'
        $leftColumn = New-Object Windows.Controls.ColumnDefinition
        $leftColumn.Width = New-Object Windows.GridLength(300)
        $rightColumn = New-Object Windows.Controls.ColumnDefinition
        $rightColumn.Width = New-Object Windows.GridLength(1, [Windows.GridUnitType]::Star)
        $grid.ColumnDefinitions.Add($leftColumn)
        $grid.ColumnDefinitions.Add($rightColumn)

        $filePanel = New-Object Windows.Controls.DockPanel
        $filePanel.Margin = New-Object Windows.Thickness(12, 10, 8, 10)
        $fileHeading = New-Object Windows.Controls.TextBlock
        $fileHeading.Text = 'LOG FILES'
        $fileHeading.Foreground = ColorBrush '#CBA6F7'
        $fileHeading.FontSize = 11
        $fileHeading.FontWeight = 'SemiBold'
        $fileHeading.Margin = New-Object Windows.Thickness(0, 0, 0, 8)
        [Windows.Controls.DockPanel]::SetDock($fileHeading, [Windows.Controls.Dock]::Top)
        $fileList = New-Object Windows.Controls.ListBox
        $fileList.DisplayMemberPath = 'RelativePath'
        $fileList.ItemsSource = $group.Files
        $fileList.Background = ColorBrush '#181825'
        $fileList.Foreground = ColorBrush '#CDD6F4'
        $fileList.BorderBrush = ColorBrush '#45475A'
        [Windows.Controls.ScrollViewer]::SetHorizontalScrollBarVisibility($fileList, [Windows.Controls.ScrollBarVisibility]::Auto)
        $filePanel.Children.Add($fileHeading) | Out-Null
        $filePanel.Children.Add($fileList) | Out-Null
        [Windows.Controls.Grid]::SetColumn($filePanel, 0)

        $viewPanel = New-Object Windows.Controls.DockPanel
        $viewPanel.Margin = New-Object Windows.Thickness(8, 10, 12, 10)
        $pathText = New-Object Windows.Controls.TextBlock
        $pathText.Text = 'Select a log file to view its latest lines.'
        $pathText.Foreground = ColorBrush '#6C7086'
        $pathText.FontSize = 11
        $pathText.TextWrapping = 'Wrap'
        $pathText.Margin = New-Object Windows.Thickness(0, 0, 0, 8)
        [Windows.Controls.DockPanel]::SetDock($pathText, [Windows.Controls.Dock]::Top)
        $viewer = New-Object Windows.Controls.TextBox
        $viewer.IsReadOnly = $true
        $viewer.AcceptsReturn = $true
        $viewer.AcceptsTab = $true
        $viewer.TextWrapping = 'NoWrap'
        $viewer.VerticalScrollBarVisibility = 'Auto'
        $viewer.HorizontalScrollBarVisibility = 'Auto'
        $viewer.FontFamily = 'Consolas'
        $viewer.FontSize = 11
        $viewer.Background = ColorBrush '#181825'
        $viewer.Foreground = ColorBrush '#CDD6F4'
        $viewer.BorderBrush = ColorBrush '#45475A'
        $viewPanel.Children.Add($pathText) | Out-Null
        $viewPanel.Children.Add($viewer) | Out-Null
        [Windows.Controls.Grid]::SetColumn($viewPanel, 1)

        $grid.Children.Add($filePanel) | Out-Null
        $grid.Children.Add($viewPanel) | Out-Null
        $tab.Content = $grid
        $group.Tab = $tab
        $group.List = $fileList
        $group.Viewer = $viewer
        $group.PathText = $pathText
        $fileList.Tag = $group
        $fileList.Add_SelectionChanged({
            if ($this.SelectedItem) { Start-LogRead $this.Tag ([string]$this.SelectedItem.FullName) }
        })
        $script:LogGroups += $group
        $LogProgramTabs.Items.Add($tab) | Out-Null
    }
}
function Start-LogOperation([string]$Mode, $Group, [string]$Path) {
    if ($script:LogJob) {
        $txtLogStatus.Text = 'A log operation is already running.'
        return
    }
    $rs = $null
    $ps = $null
    try {
        $rs = [runspacefactory]::CreateRunspace()
        $rs.Open()
        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddScript($script:LogScript.ToString()).AddArgument($Mode).AddArgument([string]$script:LogRoot).AddArgument($Path)
        $script:LogJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Mode = $Mode; Group = $Group; Path = $Path }
        if ($Mode -eq 'Scan') {
            $btnLogRefresh.IsEnabled = $false
            $txtLogStatus.Text = "Scanning $($script:LogRoot)..."
        } else {
            foreach ($item in $script:LogGroups) { $item.List.IsEnabled = $false }
            $txtLogStatus.Text = "Reading $([IO.Path]::GetFileName($Path))..."
        }
    } catch {
        $script:LogJob = $null
        if ($ps) { $ps.Dispose() }
        if ($rs) { if ($rs.RunspaceStateInfo.State -eq 'Opened') { $rs.Close() }; $rs.Dispose() }
        $btnLogRefresh.IsEnabled = $true
        foreach ($item in $script:LogGroups) { $item.List.IsEnabled = $true }
        $txtLogStatus.Text = "Could not start log operation: $($_.Exception.Message)"
    }
}
function Start-LogScan { Start-LogOperation 'Scan' $null '' }
function Start-LogRead($Group, [string]$Path) { Start-LogOperation 'Read' $Group $Path }
function Complete-LogOperation {
    $job = $script:LogJob
    $script:LogJob = $null
    $btnLogRefresh.IsEnabled = $true
    foreach ($item in $script:LogGroups) { $item.List.IsEnabled = $true }
    $result = $null
    try { $result = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch { $result = [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $result) { $txtLogStatus.Text = 'The log operation returned no result.'; return }
    if (-not $result.Ok) { $txtLogStatus.Text = "Log operation failed: $($result.Error)"; return }

    if ($job.Mode -eq 'Scan') {
        foreach ($group in $script:LogGroups) { $group.Files.Clear() }
        foreach ($file in @($result.Files)) {
            $target = $null
            foreach ($group in $script:LogGroups) {
                if ($group.Name -eq 'Other') { continue }
                $matchesGroup = $false
                if ($group.Name -eq 'POS') {
                    $matchesGroup = ($file.Name -match '(?i)^pos') -or
                        ($file.RelativePath -match '(?i)(^|[\\/._ -])pos([\\/._ -]|$)|point.?of.?sale')
                } else {
                    $matchesGroup = $file.RelativePath -match $group.Pattern
                }
                if ($matchesGroup) { $target = $group; break }
            }
            if (-not $target) { $target = $script:LogGroups | Where-Object { $_.Name -eq 'Other' } | Select-Object -First 1 }
            if ($target) { $target.Files.Add($file) }
        }
        foreach ($group in $script:LogGroups) {
            $group.Tab.Header = '{0} ({1})' -f $group.Label, $group.Files.Count
        }
        $script:LastLogScan = Get-Date
        $count = @($result.Files).Count
        if ($count -eq 0) {
            $txtLogStatus.Text = "No supported text log files from the last 5 days found in $($script:LogRoot)."
        } else {
            $txtLogStatus.Text = "Found $count log file(s) from the last 5 days in $($script:LogRoot). Select a program and file; previews show up to the latest 5,000 lines."
        }
        return
    }

    $group = $job.Group
    $group.Content = [string]$result.Text
    $group.Lines = @(ConvertTo-LogLines $group.Content)
    $tailNote = if ($result.Truncated) { ' (showing the latest 5,000 lines)' } else { '' }
    $fileName = [IO.Path]::GetFileName([string]$result.Path)
    $group.PathText.Text = "${fileName}  |  $([string]$result.Path)$tailNote"
    Update-LogFilter $group
}
function ConvertTo-LogLines([string]$Text) {
    $timestampPattern = '(?<!\d)(?:\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:[.,]\d+)?(?:Z|[+-]\d{2}:?\d{2})?|\d{1,2}/\d{1,2}/\d{4}[ T]\d{1,2}:\d{2}:\d{2}(?:[.,]\d+)?)(?!\d)'
    $entries = New-Object 'System.Collections.Generic.List[object]'
    foreach ($line in ($Text -split "`r?`n")) {
        $timestamp = $null
        $timestampMatch = [regex]::Match($line, $timestampPattern)
        if ($timestampMatch.Success) {
            $parsed = [datetime]::MinValue
            if ([datetime]::TryParse($timestampMatch.Value, [Globalization.CultureInfo]::InvariantCulture,
                    [Globalization.DateTimeStyles]::AssumeLocal, [ref]$parsed)) {
                $timestamp = $parsed
            }
        }
        $severity = 'Other'
        if ($line -match '(?i)\b(error|err|fatal|critical|exception|fail(?:ed|ure)?)\b') { $severity = 'Error' }
        elseif ($line -match '(?i)\b(warn(?:ing)?|wrn)\b') { $severity = 'Warning' }
        [void]$entries.Add([PSCustomObject]@{ Text = $line; Timestamp = $timestamp; Severity = $severity })
    }
    return $entries.ToArray()
}
function Update-LogFilter($Group) {
    if (-not $Group) {
        $tab = $LogProgramTabs.SelectedItem
        if (-not $tab -or -not $tab.Tag) { return }
        $Group = $tab.Tag
    }
    if (-not $Group.Content) { return }
    $severityFilter = 'All'
    if ($cmbLogSeverity.SelectedItem) { $severityFilter = [string]$cmbLogSeverity.SelectedItem.Tag }
    $timeFilter = 'All'
    if ($cmbLogTime.SelectedItem) { $timeFilter = [string]$cmbLogTime.SelectedItem.Tag }
    $now = Get-Date
    $visible = @($Group.Lines | Where-Object {
        $entry = $_
        $severityMatch = $true
        if ($severityFilter -eq 'Error') { $severityMatch = ($entry.Severity -eq 'Error') }
        elseif ($severityFilter -eq 'Warning') { $severityMatch = ($entry.Severity -eq 'Warning') }
        elseif ($severityFilter -eq 'ErrorWarning') { $severityMatch = ($entry.Severity -in @('Error', 'Warning')) }
        $timeMatch = $true
        if ($timeFilter -ne 'All') {
            $timeMatch = $false
            if ($null -ne $entry.Timestamp) {
                switch ($timeFilter) {
                    'Hour' { $timeMatch = $entry.Timestamp -ge $now.AddHours(-1) }
                    'Day' { $timeMatch = $entry.Timestamp -ge $now.AddHours(-24) }
                    'Today' { $timeMatch = $entry.Timestamp.Date -eq $now.Date }
                }
            }
        }
        $severityMatch -and $timeMatch
    })
    $Group.Viewer.Text = [string]::Join([Environment]::NewLine, [string[]]@($visible | ForEach-Object { $_.Text }))
    $Group.Viewer.CaretIndex = 0
    $Group.Viewer.ScrollToHome()
    $timestampCount = @($Group.Lines | Where-Object { $null -ne $_.Timestamp }).Count
    $errorCount = @($Group.Lines | Where-Object { $_.Severity -eq 'Error' }).Count
    $warningCount = @($Group.Lines | Where-Object { $_.Severity -eq 'Warning' }).Count
    $txtLogStatus.Text = "Showing $($visible.Count) of $($Group.Lines.Count) lines; detected $timestampCount timestamps, $errorCount errors, and $warningCount warnings."
}
function Find-LogText {
    $query = $txtLogSearch.Text
    if (-not $query) { $txtLogStatus.Text = 'Enter text to find in the selected log.'; return }
    $tab = $LogProgramTabs.SelectedItem
    if (-not $tab -or -not $tab.Tag -or -not $tab.Tag.Content) { $txtLogStatus.Text = 'Select and load a log file first.'; return }
    $viewer = $tab.Tag.Viewer
    $start = $viewer.SelectionStart + [Math]::Max(1, $viewer.SelectionLength)
    if ($start -ge $viewer.Text.Length) { $start = 0 }
    $index = $viewer.Text.IndexOf($query, $start, [StringComparison]::OrdinalIgnoreCase)
    if ($index -lt 0 -and $start -gt 0) { $index = $viewer.Text.IndexOf($query, 0, [StringComparison]::OrdinalIgnoreCase) }
    if ($index -lt 0) { $txtLogStatus.Text = "'$query' was not found in the displayed log lines."; return }
    $viewer.Focus()
    $viewer.Select($index, $query.Length)
    $viewer.ScrollToLine($viewer.GetLineIndexFromCharacterIndex($index))
    $lineNumber = $viewer.GetLineIndexFromCharacterIndex($index) + 1
    $txtLogStatus.Text = "Found '$query' on displayed line $lineNumber."
}
$btnLogRefresh.Add_Click({ Start-LogScan })
$btnLogFind.Add_Click({ Find-LogText })
$cmbLogSeverity.Add_SelectionChanged({ Update-LogFilter })
$cmbLogTime.Add_SelectionChanged({ Update-LogFilter })
$txtLogSearch.Add_KeyDown({ if ($_.Key -eq 'Return') { Find-LogText } })
# ------------------------------------------------------------
# READERS TAB (swiper units + reader units) - read-only
# Swiper_Units -> Game_Swipers (Game_Id) for the description and retired flag (Game_Master_List for the game's retired flag).
# Reader_Units is matched to its swiper unit by Swiper_Id + Location_Id.
# Reader type: STP when Reader_Units.STP_Software_Hash has a value, otherwise STS.
# ------------------------------------------------------------
$script:ReaderScript = {
    param($sqlServer, $knownDb)
    $o = [ordered]@{ Ok = $false; Error = ''; Database = ''; Swipers = @(); Readers = @() }
    function Get-Deepest($err) { $e = $err.Exception; while ($e.InnerException) { $e = $e.InnerException }; $e.Message }
    function New-Conn([string]$db) {
        $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
        $b['Data Source']            = $sqlServer
        $b['Initial Catalog']        = $db
        $b['Integrated Security']    = $true
        $b['TrustServerCertificate'] = $true
        $b['Connect Timeout']        = 5
        $b['Application Name']       = 'EMBED Services Dashboard'
        New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
    }
    function Get-Rows($conn, [string]$sql) {
        $cmd = $conn.CreateCommand(); $cmd.CommandTimeout = 30; $cmd.CommandText = $sql
        $dt = New-Object System.Data.DataTable
        $dt.Load($cmd.ExecuteReader())
        foreach ($r in $dt.Rows) {
            $h = [ordered]@{}
            foreach ($c in $dt.Columns) { $v = $r[$c]; if ($v -is [DBNull]) { $v = $null }; $h[$c.ColumnName] = $v }
            [PSCustomObject]$h
        }
    }
    $swiperSql = @"
SELECT su.Swiper_Id, su.Location_Id, RTRIM(su.Game_Id) AS Game_Id,
       CAST(su.Status AS int) AS Status, CAST(su.Paused AS int) AS Paused, su.LastComms,
       RTRIM(gs.Swiper_Description) AS Swiper_Description, gs.Retired AS Swiper_Retired,
       gml.Retired AS Game_Retired
FROM dbo.Swiper_Units su
OUTER APPLY (SELECT TOP 1 g.* FROM dbo.Game_Swipers g
             WHERE g.Game_Id = su.Game_Id
             ORDER BY CASE WHEN g.Location_Id = su.Location_Id THEN 0 ELSE 1 END) gs
LEFT JOIN dbo.Game_Master_List gml ON gml.Game_ML_Id = gs.Game_ML_Id
"@
    $readerSql = @"
SELECT RTRIM(Reader_Id) AS Reader_Id, Swiper_Id, Location_Id, RTRIM(IPAddress) AS IPAddress,
       CASE WHEN NULLIF(LTRIM(RTRIM(STP_Software_Hash)), '') IS NULL THEN 'STS' ELSE 'STP' END AS ReaderType
FROM dbo.Reader_Units
"@
    $cn = $null
    try {
        $cn = New-Conn 'master'
        $cn.Open()
        $dbs = @(Get-Rows $cn 'SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0 ORDER BY name' | ForEach-Object { [string]$_.name })
        $cn.Dispose(); $cn = $null
        $order = @(); if ($knownDb -and ($dbs -contains $knownDb)) { $order += $knownDb }; $order += @($dbs | Where-Object { $_ -ne $knownDb })
        foreach ($db in $order) {
            $c = New-Conn $db
            try {
                $c.Open()
                $chk = @(Get-Rows $c "SELECT OBJECT_ID('dbo.Swiper_Units') AS S, OBJECT_ID('dbo.Reader_Units') AS R, OBJECT_ID('dbo.Game_Swipers') AS G, OBJECT_ID('dbo.Game_Master_List') AS M")[0]
                if (-not $chk.S -or -not $chk.R -or -not $chk.G -or -not $chk.M) { continue }
                $o.Database = $db
                $o.Swipers  = @(Get-Rows $c $swiperSql)
                $o.Readers  = @(Get-Rows $c $readerSql)
                break
            } catch {
                if ($o.Database) { throw }            # found the right database but the query failed - report it
            } finally { $c.Dispose() }
        }
        if (-not $o.Database) { throw 'No database with Swiper_Units, Reader_Units, Game_Swipers and Game_Master_List was found.' }
        $o.Ok = $true
    } catch {
        $o.Error = Get-Deepest $_
    } finally { if ($cn) { $cn.Dispose() } }
    [PSCustomObject]$o
}
$script:ReaderJob      = $null
$script:RdPingJob      = $null
$script:RdUnifiJob     = $null
$script:RdUnifiDetectJob = $null
$script:ReaderGeneration = 0
$script:ReaderRows     = @()
$script:ReaderInfo     = $null
$script:LastReaderLoad = [datetime]::MinValue
$script:ReaderType     = 'All'
$script:ReaderList     = New-Object System.Collections.ObjectModel.ObservableCollection[PSObject]
$dgReaders.ItemsSource = $script:ReaderList
function Set-RdStatus([string]$text, [string]$hex) { $txtRdStatus.Text = $text; $txtRdStatus.Foreground = ColorBrush $hex }
function Start-ReaderLoad {
    if ($script:ReaderJob) { return }
    $script:LastReaderLoad = Get-Date
    $known = ''
    if ($script:SqlInfo -and $script:SqlInfo.Ok -and $script:SqlInfo.PSObject.Properties['Database']) { $known = [string]$script:SqlInfo.Database }
    elseif ($script:DbVer -and $script:DbVer.Ok -and $script:DbVer.PSObject.Properties['Database']) { $known = [string]$script:DbVer.Database }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ReaderScript.ToString()).AddArgument([string]$script:GuruSqlServer).AddArgument($known)
        $script:ReaderJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
        $btnRdRefresh.IsEnabled = $false
        Set-RdStatus "Reading units from $($script:GuruSqlServer)..." '#89B4FA'
    } catch {
        $script:ReaderJob = $null
        $btnRdRefresh.IsEnabled = $true
        Set-RdStatus "Could not start: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-ReaderLoad {
    $job = $script:ReaderJob
    $script:ReaderJob = $null
    $btnRdRefresh.IsEnabled = $true
    $r = $null
    try     { $r = @($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1 }
    catch   { $r = [PSCustomObject]@{ Ok = $false; Error = $_.Exception.Message } }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if (-not $r) { $r = [PSCustomObject]@{ Ok = $false; Error = 'The query returned nothing.' } }
    $script:ReaderInfo = $r
    if (-not $r.Ok) { Set-RdStatus "Could not read units from $($script:GuruSqlServer): $($r.Error)" '#F38BA8'; return }

    # Readers by swiper (Swiper_Id + Location_Id)
    $rdBySwiper = @{}
    foreach ($rd in @($r.Readers)) { $rdBySwiper["$($rd.Swiper_Id)|$($rd.Location_Id)"] = $rd }
    $used = @{}
    $rows = @()
    foreach ($s in @($r.Swipers)) {
        $key = "$($s.Swiper_Id)|$($s.Location_Id)"
        $rd  = $rdBySwiper[$key]; if ($rd) { $used[$key] = $true }
        $retired = ($null -ne $s.Swiper_Retired) -or ($null -ne $s.Game_Retired)
        $rows += [PSCustomObject]@{
            Type        = $(if ($rd) { [string]$rd.ReaderType } else { '—' })
            Description = [string]$s.Swiper_Description
            GameId      = [string]$s.Game_Id
            ReaderId    = $(if ($rd) { [string]$rd.Reader_Id } else { '' })
            Ip          = $(if ($rd) { [string]$rd.IPAddress } else { '' })
            Paused      = $(if ([int]$s.Paused -eq 1) { 'Yes' } else { 'No' })
            Online      = $(if ($rd -and ([string]$rd.IPAddress).Trim()) { 'Checking...' } else { '' })
            LastComms   = $(if ($s.LastComms) { ([datetime]$s.LastComms).ToString('yyyy-MM-dd HH:mm') } else { '' })
            UnifiStatus = ''
            UnifiAp     = ''
            UnifiMac    = ''
            UnifiApUptime = ''
            UnifiApRetries = ''
            Retired     = $retired
            IsSwiper    = $true
        }
    }
    # Readers not attached to any swiper unit are old readers - leave them out of the list and the counts
    $orphans = @($r.Readers | Where-Object { -not $used.ContainsKey("$($_.Swiper_Id)|$($_.Location_Id)") }).Count
    $script:ReaderRows = @($rows | Sort-Object Description, GameId)
    $script:ReaderGeneration++
    if (-not $script:RdUnifiJob) { $txtRdUnifiStatus.Text = 'Reader list refreshed. Check UniFi again for current matches.' }

    # Hard counts (retired swiper units left out)
    $active   = @($rows | Where-Object { $_.IsSwiper -and -not $_.Retired })
    $retiredN = @($rows | Where-Object { $_.IsSwiper -and $_.Retired }).Count
    $readers  = @($r.Readers | Where-Object { $used.ContainsKey("$($_.Swiper_Id)|$($_.Location_Id)") })
    $txtRdSwipers.Text    = [string]$active.Count
    $txtRdSwipersSub.Text = if ($retiredN -gt 0) { "active  ($retiredN retired not counted)" } else { 'active' }
    $txtRdReaders.Text    = [string]$readers.Count
    $txtRdReadersSub.Text = 'pinging...'
    $txtRdSts.Text    = [string]@($readers | Where-Object { $_.ReaderType -eq 'STS' }).Count
    $txtRdStp.Text    = [string]@($readers | Where-Object { $_.ReaderType -eq 'STP' }).Count
    $txtRdPaused.Text = [string]@($active | Where-Object { $_.Paused -eq 'Yes' }).Count

    Update-ReaderList
    $hidden = if ($orphans -gt 0) { "  $orphans old reader(s) with no swiper unit hidden." } else { '' }
    Set-RdStatus ("Loaded from {0} on {1} at {2}.{3}" -f $r.Database, $script:GuruSqlServer, (Get-Date).ToString('HH:mm:ss'), $hidden) '#A6E3A1'
    Start-ReaderPing
}
# Pings every reader IP once (same ping job as the Access Points tab) and fills the Online column
function Start-ReaderPing {
    if ($script:RdPingJob) { return }
    $ips = @($script:ReaderRows | ForEach-Object { ([string]$_.Ip).Trim() } | Where-Object { $_ -match '^\d{1,3}(\.\d{1,3}){3}$' } | Select-Object -Unique)
    if ($ips.Count -eq 0) { $txtRdReadersSub.Text = 'no reader IPs to ping'; return }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ApScript.ToString()).AddArgument([string[]]$ips).AddArgument($false)
        $script:RdPingJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke() }
    } catch {
        $script:RdPingJob = $null
        $txtRdReadersSub.Text = 'ping could not start'
    }
}
function Complete-ReaderPing {
    $job = $script:RdPingJob
    $script:RdPingJob = $null
    $res = @()
    try     { $res = @($job.PS.EndInvoke($job.Handle)) }
    catch   { $txtRdReadersSub.Text = 'ping failed'; return }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    $map = @{}; foreach ($x in $res) { if ($x) { $map[[string]$x.Ip] = $x } }
    $on = 0; $off = 0
    foreach ($row in $script:ReaderRows) {
        $ip = ([string]$row.Ip).Trim()
        if (-not $ip) { continue }
        $p = $map[$ip]
        if     ($p -and $p.Ok) { $row.Online = 'Online' }
        elseif ($p)            { $row.Online = 'No reply' }
        else                   { $row.Online = 'Bad IP' }
        if (-not $row.Retired) { if ($row.Online -eq 'Online') { $on++ } else { $off++ } }
    }
    $txtRdReadersSub.Text = "$on online  ·  $off no reply"
    Update-ReaderList
}
function Update-ReaderList {
    $q   = $txtRdSearch.Text.Trim()
    $ret = [bool]$chkRdRetired.IsChecked
    $script:ReaderList.Clear()
    foreach ($x in $script:ReaderRows) {
        if ($x.Retired -and -not $ret) { continue }
        if ($script:ReaderType -ne 'All' -and $x.Type -ne $script:ReaderType) { continue }
        if ($q) {
            $hay = "$($x.Description) $($x.GameId) $($x.ReaderId) $($x.Ip)"
            if ($hay.IndexOf($q, [StringComparison]::OrdinalIgnoreCase) -lt 0) { continue }
        }
        $script:ReaderList.Add($x)
    }
    $txtRdCount.Text = "$($script:ReaderList.Count) shown of $(@($script:ReaderRows).Count)"
}
function Set-ReaderType([string]$t) {
    $script:ReaderType = $t
    foreach ($p in @(@($btnRdAll, 'All'), @($btnRdSts, 'STS'), @($btnRdStp, 'STP'))) {
        $p[0].Style = $window.FindResource($(if ($p[1] -eq $t) { 'BtnPurple' } else { 'BtnBase' }))
    }
    Update-ReaderList
}
function Get-ReaderTabText {
    $r = $script:ReaderInfo
    if (-not $r -or -not $r.Ok) { return 'Readers: not loaded' }
    $lines = @(
        "Server: $env:COMPUTERNAME   Database: $($r.Database) on $($script:GuruSqlServer)",
        "Swiper units: $($txtRdSwipers.Text) ($($txtRdSwipersSub.Text))   Reader units: $($txtRdReaders.Text)   STS: $($txtRdSts.Text)   STP: $($txtRdStp.Text)   Paused: $($txtRdPaused.Text)",
        "",
        (@('Type','Description','Game Id','Reader Id','IP','Paused','Online','Last comms','UniFi match','UniFi AP','UniFi MAC','AP uptime','AP radio TX retries') -join "`t")
    )
    foreach ($x in $script:ReaderList) {
        $lines += (@($x.Type, $x.Description, $x.GameId, $x.ReaderId, $x.Ip, $x.Paused, $x.Online, $x.LastComms, $x.UnifiStatus, $x.UnifiAp, $x.UnifiMac, $x.UnifiApUptime, $x.UnifiApRetries) -join "`t")
    }
    $lines -join "`r`n"
}
function Get-ReaderUnifiOrigin([string]$text) {
    $uri = $null
    if (-not [uri]::TryCreate($text.Trim(), [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -ne 'https' -or
        $uri.UserInfo -or $uri.Query -or $uri.Fragment -or $uri.AbsolutePath -ne '/') {
        throw 'Enter an HTTPS console origin only, e.g. https://192.168.1.1.'
    }
    if ($uri.Host -eq 'unifi.ui.com') { throw 'Use the local console address, not unifi.ui.com.' }
    return $uri.GetLeftPart([UriPartial]::Authority)
}
$script:ReaderUnifiDetectScript = {
    param([string]$mode, [string]$origin, [int[]]$ports)
    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    if (-not ('EmbedDashboard.UnifiCertificateProbe' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
namespace EmbedDashboard {
    public sealed class UnifiProbeResult {
        public string Fingerprint { get; set; }
        public string Subject { get; set; }
        public string Expires { get; set; }
        public string CertificateErrors { get; set; }
    }
    public static class UnifiCertificateProbe {
        public static UnifiProbeResult Read(string host, int port) {
            using (var client = new TcpClient()) {
                if (!client.ConnectAsync(host, port).Wait(5000)) throw new TimeoutException("Connection timed out.");
                SslPolicyErrors errors = SslPolicyErrors.None;
                using (var stream = new SslStream(client.GetStream(), false,
                    delegate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors policyErrors) {
                        errors = policyErrors;
                        return certificate != null;
                    })) {
                    if (!stream.AuthenticateAsClientAsync(host).Wait(5000)) throw new TimeoutException("TLS handshake timed out.");
                    using (var certificate = new X509Certificate2(stream.RemoteCertificate))
                    using (var sha = SHA256.Create()) {
                        return new UnifiProbeResult {
                            Fingerprint = BitConverter.ToString(sha.ComputeHash(certificate.RawData)).Replace("-", ""),
                            Subject = certificate.Subject,
                            Expires = certificate.NotAfter.ToString("yyyy-MM-dd HH:mm:ss"),
                            CertificateErrors = errors.ToString()
                        };
                    }
                }
            }
        }
    }
}
'@
    }
    if ($mode -eq 'Certificate') {
        $uri = [uri]$origin
        $result = [EmbedDashboard.UnifiCertificateProbe]::Read($uri.DnsSafeHost, $uri.Port)
        [PSCustomObject]@{ Origin = $origin; Certificate = $result }
    } elseif ($mode -eq 'Local') {
        $found = @(); $failures = @()
        foreach ($port in $ports) {
            try {
                $cert = [EmbedDashboard.UnifiCertificateProbe]::Read('127.0.0.1', $port)
                $found += [PSCustomObject]@{ Origin = "https://127.0.0.1:$port"; Subject = $cert.Subject }
            } catch {
                $errorDetail = $_.Exception
                while ($errorDetail.InnerException) { $errorDetail = $errorDetail.InnerException }
                $failures += "Port ${port}: $($errorDetail.Message)"
            }
        }
        [PSCustomObject]@{ Candidates = $found; Failures = $failures }
    } else { throw 'Unknown UniFi discovery operation.' }
}
function Start-ReaderUnifiDetection([string]$mode) {
    if ($script:RdUnifiDetectJob) { return }
    $origin = ''
    if ($mode -eq 'Certificate') {
        try { $origin = Get-ReaderUnifiOrigin $txtRdUnifiUrl.Text }
        catch { $txtRdUnifiStatus.Text = $_.Exception.Message; return }
    }
    $rs = $null; $ps = $null
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ReaderUnifiDetectScript.ToString()).AddArgument($mode).AddArgument($origin).AddArgument([int[]]@(11143, 8443))
        $script:RdUnifiDetectJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Mode = $mode; Origin = $origin }
        $btnRdUnifiCert.IsEnabled = $false; $btnRdUnifiLocal.IsEnabled = $false
        $txtRdUnifiStatus.Text = if ($mode -eq 'Certificate') { 'Reading the server certificate (no API key sent)...' } else { 'Checking local HTTPS ports 11143 and 8443 (no API key sent)...' }
    } catch {
        if ($ps) { $ps.Dispose() }
        if ($rs) { $rs.Dispose() }
        $txtRdUnifiStatus.Text = "Could not start detection: $($_.Exception.Message)"
    }
}
function Complete-ReaderUnifiDetection {
    $job = $script:RdUnifiDetectJob
    $script:RdUnifiDetectJob = $null
    $btnRdUnifiCert.IsEnabled = $true; $btnRdUnifiLocal.IsEnabled = $true
    try {
        $response = @($job.PS.EndInvoke($job.Handle))
        if ($job.PS.HadErrors) { throw $job.PS.Streams.Error[0] }
        if ($response.Count -ne 1) { throw 'Detection returned no result.' }
        $result = $response[0]
        if ($job.Mode -eq 'Local') {
            $candidates = @($result.Candidates)
            if ($candidates.Count -eq 0) { throw "No local HTTPS listeners found. $($result.Failures -join ' ')" }
            $warning = "These are HTTPS listeners, not verified UniFi installations. Confirm the address is your UniFi server before sending an API key.`r`nLegacy Network Server on port 8443 may not support this API."
            if ($candidates.Count -eq 1) {
                $answer = [System.Windows.MessageBox]::Show("$warning`r`n`r`nUse $($candidates[0].Origin)?", 'Local UniFi candidate', 'YesNo', 'Warning')
                if ($answer -ne 'Yes') { $txtRdUnifiStatus.Text = 'Local detection cancelled.'; return }
                $chosen = $candidates[0]
            } else {
                $answer = [System.Windows.MessageBox]::Show("$warning`r`n`r`nYes: $($candidates[0].Origin)`r`nNo: $($candidates[1].Origin)`r`nCancel: keep the current address.", 'Local UniFi candidates', 'YesNoCancel', 'Warning')
                if ($answer -eq 'Cancel') { $txtRdUnifiStatus.Text = 'Local detection cancelled.'; return }
                $chosen = if ($answer -eq 'Yes') { $candidates[0] } else { $candidates[1] }
            }
            $txtRdUnifiUrl.Text = $chosen.Origin
            $txtRdUnifiStatus.Text = "Selected $($chosen.Origin). Confirm it is UniFi; use Detect Certificate or your chosen TLS setting."
        } else {
            $current = Get-ReaderUnifiOrigin $txtRdUnifiUrl.Text
            if ($current -ne $job.Origin) { throw 'The UniFi URL changed during detection. Run Detect Certificate again.' }
            $cert = $result.Certificate
            $previous = [string]$script:UnifiConfig['CertificateSha256']
            $changed = if ($previous -and $script:UnifiConfig['CertificateOrigin'] -eq $job.Origin -and $previous -ne $cert.Fingerprint) { "WARNING: This differs from the previously saved fingerprint.`r`n`r`n" } else { '' }
            $message = "${changed}Server: $($job.Origin)`r`nSubject: $($cert.Subject)`r`nExpires: $($cert.Expires)`r`nCertificate errors: $($cert.CertificateErrors)`r`nSHA-256: $($cert.Fingerprint)`r`n`r`nThis connection did not verify the server. Compare this fingerprint through a separate trusted channel before saving it. Save this fingerprint for this address?"
            if ([System.Windows.MessageBox]::Show($message, 'Verify UniFi certificate', 'YesNo', 'Warning') -ne 'Yes') {
                $txtRdUnifiStatus.Text = 'Certificate not saved.'; return
            }
            $oldOrigin = $script:UnifiConfig['CertificateOrigin']; $oldPin = $script:UnifiConfig['CertificateSha256']
            $script:UnifiConfig['CertificateOrigin'] = $job.Origin
            $script:UnifiConfig['CertificateSha256'] = $cert.Fingerprint
            try { Save-Config -ThrowOnError }
            catch { $script:UnifiConfig['CertificateOrigin'] = $oldOrigin; $script:UnifiConfig['CertificateSha256'] = $oldPin; throw }
            $txtRdUnifiCert.Text = $cert.Fingerprint
            $chkRdUnifiInsecure.IsChecked = $false
            $txtRdUnifiStatus.Text = "Saved certificate fingerprint for $($job.Origin)."
        }
    } catch {
        $errorDetail = $_.Exception
        while ($errorDetail.InnerException) { $errorDetail = $errorDetail.InnerException }
        $txtRdUnifiStatus.Text = "Detection failed: $($errorDetail.Message)"
    } finally { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() }
}
$script:ReaderUnifiScript = {
    param([string]$origin, [string]$apiKey, [string]$siteId, [string[]]$ips, [string]$certificateSha256, [bool]$skipCertificateValidation = $false)
    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $base = "$origin/proxy/network/integration/v1"
    $headers = @{ 'X-API-Key' = $apiKey; Accept = 'application/json' }
    if ($certificateSha256 -and $skipCertificateValidation) { throw 'Choose certificate pinning or skipping verification, not both.' }
    if ($certificateSha256 -or $skipCertificateValidation) {
        if (-not ('EmbedDashboard.UnifiCertificatePin' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
namespace EmbedDashboard {
    public sealed class UnifiCertificatePin {
        private readonly string expected;
        public UnifiCertificatePin(string fingerprint) { expected = fingerprint; }
        public RemoteCertificateValidationCallback Callback { get { return Validate; } }
        public bool Validate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors) {
            if (certificate == null) return false;
            using (var sha = SHA256.Create()) {
                string actual = BitConverter.ToString(sha.ComputeHash(certificate.GetRawCertData())).Replace("-", "");
                return String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
    public sealed class UnifiUnverifiedCertificate {
        public RemoteCertificateValidationCallback Callback { get { return Validate; } }
        public bool Validate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors) {
            return certificate != null;
        }
    }
}
'@
        }
        if ($skipCertificateValidation) { $pin = New-Object EmbedDashboard.UnifiUnverifiedCertificate }
        else { $pin = New-Object EmbedDashboard.UnifiCertificatePin($certificateSha256) }
    }
    function Get-Unifi([string]$path) {
        if (-not $certificateSha256 -and -not $skipCertificateValidation) {
            return Invoke-RestMethod -Uri "$base$path" -Method Get -Headers $headers -UseBasicParsing -TimeoutSec 15 -MaximumRedirection 0
        }
        $request = [System.Net.HttpWebRequest]::Create("$base$path")
        $request.Method = 'GET'
        $request.AllowAutoRedirect = $false
        $request.Timeout = 15000
        $request.ReadWriteTimeout = 15000
        $request.Accept = 'application/json'
        $request.Headers.Add('X-API-Key', $apiKey)
        $request.ServerCertificateValidationCallback = $pin.Callback
        $response = $null; $reader = $null
        try {
            $response = $request.GetResponse()
            $code = [int]$response.StatusCode
            if ($code -lt 200 -or $code -ge 300) { throw "UniFi returned HTTP $code. Redirects are not followed." }
            $reader = New-Object IO.StreamReader($response.GetResponseStream())
            return ($reader.ReadToEnd() | ConvertFrom-Json)
        } finally {
            if ($reader) { $reader.Dispose() }
            if ($response) { $response.Dispose() }
        }
    }
    function Get-RequiredProperty($object, [string]$name) {
        if ($null -eq $object -or -not $object.PSObject.Properties[$name]) { throw "UniFi returned an unexpected response: missing $name." }
        return $object.$name
    }
    if (-not $siteId) {
        $sites = Get-Unifi '/sites?limit=2'
        $total = Get-RequiredProperty $sites 'totalCount'
        $data = @(Get-RequiredProperty $sites 'data')
        if ($total -ne 1 -or $data.Count -ne 1) { throw 'UniFi did not return exactly one site. Enter the site UUID in Site ID.' }
        $siteId = [string](Get-RequiredProperty $data[0] 'id')
    }
    $siteGuid = [guid]::Empty
    if (-not [guid]::TryParse($siteId, [ref]$siteGuid)) { throw 'UniFi site ID must be a UUID.' }
    $siteId = $siteGuid.ToString()
    $aps = @{}
    $results = @()
    foreach ($ip in $ips) {
        $filter = [uri]::EscapeDataString("ipAddress.eq('$ip')")
        $page = Get-Unifi "/sites/$siteId/clients?limit=2&filter=$filter"
        $total = Get-RequiredProperty $page 'totalCount'
        $clients = @(Get-RequiredProperty $page 'data')
        if ($total -lt 0 -or ($total -eq 0 -and $clients.Count -ne 0) -or ($total -eq 1 -and $clients.Count -ne 1)) {
            throw 'UniFi returned an inconsistent client page.'
        }
        $status = 'Not found'; $ap = ''; $mac = ''; $uptime = ''; $retries = ''; $healthError = ''
        if ($total -gt 1) { $status = 'Ambiguous IP' }
        elseif ($total -eq 1) {
            $client = $clients[0]
            if ([string](Get-RequiredProperty $client 'ipAddress') -ne $ip) { throw 'UniFi returned a client outside the requested IP filter.' }
            $type = [string](Get-RequiredProperty $client 'type')
            $status = "IP match: $type"
            if ($type -in @('WIRELESS', 'WIRED')) {
                $mac = [string](Get-RequiredProperty $client 'macAddress')
                if ($type -eq 'WIRELESS') {
                    $deviceId = [guid]::Empty
                    if (-not [guid]::TryParse([string](Get-RequiredProperty $client 'uplinkDeviceId'), [ref]$deviceId)) { throw 'UniFi returned an invalid access point ID.' }
                    $deviceKey = $deviceId.ToString()
                    if (-not $aps.ContainsKey($deviceKey)) {
                        $device = Get-Unifi "/sites/$siteId/devices/$deviceKey"
                        $apName = [string](Get-RequiredProperty $device 'name')
                        $apUptime = 'N/A'; $apRetries = 'N/A'; $apHealthError = ''
                        try {
                            $stats = Get-Unifi "/sites/$siteId/devices/$deviceKey/statistics/latest"
                            if ($stats.PSObject.Properties['uptimeSec'] -and $null -ne $stats.uptimeSec) {
                                $seconds = [double]$stats.uptimeSec
                                if ([double]::IsNaN($seconds) -or [double]::IsInfinity($seconds) -or $seconds -lt 0 -or $seconds -gt [TimeSpan]::MaxValue.TotalSeconds) { throw 'Invalid AP uptime.' }
                                $duration = [TimeSpan]::FromSeconds($seconds)
                                $apUptime = '{0}d {1}h {2}m {3}s' -f $duration.Days, $duration.Hours, $duration.Minutes, $duration.Seconds
                            }
                            $interfaces = Get-RequiredProperty $stats 'interfaces'
                            if ($interfaces -and $interfaces.PSObject.Properties['radios'] -and $null -ne $interfaces.radios) {
                                $radioValues = @()
                                foreach ($radio in @($interfaces.radios)) {
                                    $frequency = Get-RequiredProperty $radio 'frequencyGHz'
                                    $frequencyText = ([double]$frequency).ToString('0.##', [Globalization.CultureInfo]::InvariantCulture)
                                    $retryText = 'N/A'
                                    if ($radio.PSObject.Properties['txRetriesPct'] -and $null -ne $radio.txRetriesPct) {
                                        $percent = [double]$radio.txRetriesPct
                                        if ([double]::IsNaN($percent) -or [double]::IsInfinity($percent) -or $percent -lt 0 -or $percent -gt 100) { throw 'Invalid AP radio retry percentage.' }
                                        $retryText = $percent.ToString('0.##', [Globalization.CultureInfo]::InvariantCulture) + '%'
                                    }
                                    $radioValues += "${frequencyText} GHz: $retryText"
                                }
                                if ($radioValues.Count) { $apRetries = $radioValues -join ', ' }
                            }
                        } catch {
                            $apUptime = 'Error'; $apRetries = 'Error'
                            $apHealthError = $_.Exception.Message
                        }
                        $aps[$deviceKey] = [PSCustomObject]@{ Name = $apName; Uptime = $apUptime; Retries = $apRetries; Error = $apHealthError }
                    }
                    $ap = $aps[$deviceKey].Name
                    $uptime = $aps[$deviceKey].Uptime
                    $retries = $aps[$deviceKey].Retries
                    $healthError = $aps[$deviceKey].Error
                }
            }
        }
        $results += [PSCustomObject]@{ Ip = $ip; Status = $status; Ap = $ap; Mac = $mac; ApUptime = $uptime; ApRetries = $retries; HealthError = $healthError }
    }
    [PSCustomObject]@{ SiteId = $siteId; Results = $results }
}
function Start-ReaderUnifi {
    if ($script:RdUnifiJob) { return }
    try { $uri = [uri](Get-ReaderUnifiOrigin $txtRdUnifiUrl.Text) }
    catch { $txtRdUnifiStatus.Text = $_.Exception.Message; return }
    $fingerprint = $txtRdUnifiCert.Text -replace '[\s:]', ''
    if ($fingerprint -and $fingerprint -notmatch '^[0-9a-fA-F]{64}$') {
        $txtRdUnifiStatus.Text = 'Certificate SHA-256 must contain exactly 64 hexadecimal characters.'
        return
    }
    $skipCertificateValidation = [bool]$chkRdUnifiInsecure.IsChecked
    if ($fingerprint -and $skipCertificateValidation) {
        $txtRdUnifiStatus.Text = 'Remove the fingerprint or uncheck Skip certificate verification.'
        return
    }
    try { $key = Get-UnifiApiKey }
    catch { $txtRdUnifiStatus.Text = $_.Exception.Message; return }
    $site = $txtRdUnifiSite.Text.Trim()
    $siteGuid = [guid]::Empty
    if ($site -and -not [guid]::TryParse($site, [ref]$siteGuid)) { $txtRdUnifiStatus.Text = 'Site ID must be a UUID.'; return }
    $counts = @{}
    foreach ($row in $script:ReaderRows) {
        $address = $null
        $ip = ([string]$row.Ip).Trim()
        if ($row.ReaderId -and [Net.IPAddress]::TryParse($ip, [ref]$address) -and $address.AddressFamily -eq [Net.Sockets.AddressFamily]::InterNetwork -and $address.ToString() -eq $ip) {
            if (-not $counts.ContainsKey($ip)) { $counts[$ip] = 0 }
            $counts[$ip]++
        }
    }
    $ips = @($counts.Keys | Where-Object { $counts[$_] -eq 1 })
    if ($ips.Count -eq 0) { $txtRdUnifiStatus.Text = 'No unique, valid reader IPv4 addresses to check. Load the Readers list first.'; return }
    if ($skipCertificateValidation) {
        $warning = "The certificate for $($uri.GetLeftPart([UriPartial]::Authority)) will not be verified. An impersonating device could receive your API key and reader information.`r`n`r`nContinue with this check?"
        if ([System.Windows.MessageBox]::Show($warning, 'Unverified UniFi connection', 'YesNo', 'Warning') -ne 'Yes') {
            $txtRdUnifiStatus.Text = 'UniFi check cancelled.'
            return
        }
    }
    foreach ($row in $script:ReaderRows) {
        $row.UnifiStatus = ''; $row.UnifiAp = ''; $row.UnifiMac = ''; $row.UnifiApUptime = ''; $row.UnifiApRetries = ''
        $ip = ([string]$row.Ip).Trim()
        if ($ip -and $counts.ContainsKey($ip) -and $counts[$ip] -gt 1) { $row.UnifiStatus = 'Duplicate reader IP' }
    }
    Update-ReaderList
    $rs = $null; $ps = $null
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ReaderUnifiScript.ToString()).AddArgument($uri.GetLeftPart([UriPartial]::Authority)).AddArgument($key).AddArgument($site).AddArgument([string[]]$ips).AddArgument($fingerprint).AddArgument($skipCertificateValidation)
        $script:RdUnifiJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Generation = $script:ReaderGeneration; Unverified = $skipCertificateValidation }
        $btnRdUnifi.IsEnabled = $false
        $txtRdUnifiStatus.Text = if ($skipCertificateValidation) { "Checking $($ips.Count) reader IPs with UniFi (certificate unverified)..." } else { "Checking $($ips.Count) reader IPs with UniFi..." }
    } catch {
        if ($ps) { $ps.Dispose() }
        if ($rs) { $rs.Dispose() }
        $txtRdUnifiStatus.Text = "Could not start UniFi check: $($_.Exception.Message)"
    }
}
function Complete-ReaderUnifi {
    $job = $script:RdUnifiJob
    $script:RdUnifiJob = $null
    $btnRdUnifi.IsEnabled = $true
    try {
        $response = @($job.PS.EndInvoke($job.Handle))
        if ($job.PS.HadErrors) { throw $job.PS.Streams.Error[0] }
        if ($response.Count -ne 1) { throw 'UniFi returned no result.' }
        if ($job.Generation -ne $script:ReaderGeneration) { throw 'The reader list changed during the check. Run Check UniFi again.' }
        $byIp = @{}
        foreach ($result in $response[0].Results) { $byIp[[string]$result.Ip] = $result }
        foreach ($row in $script:ReaderRows) {
            $ip = ([string]$row.Ip).Trim()
            if ($row.UnifiStatus -eq 'Duplicate reader IP' -or -not $ip -or -not $byIp.ContainsKey($ip)) { continue }
            $result = $byIp[$ip]
            $row.UnifiStatus = $result.Status; $row.UnifiAp = $result.Ap; $row.UnifiMac = $result.Mac
            $row.UnifiApUptime = $result.ApUptime; $row.UnifiApRetries = $result.ApRetries
        }
        Update-ReaderList
        $tls = if ($job.Unverified) { ' Certificate unverified.' } else { '' }
        $healthErrors = @($response[0].Results | Where-Object { $_.HealthError } | ForEach-Object { "$($_.Ap): $($_.HealthError)" } | Select-Object -Unique)
        $healthNote = if ($healthErrors.Count) { ' AP health errors: ' + ($healthErrors -join '; ') } else { '' }
        $txtRdUnifiStatus.Text = "Checked at $((Get-Date).ToString('HH:mm:ss')); site $($response[0].SiteId).$tls IP matches are unverified; not found does not mean offline.$healthNote"
    } catch {
        $errorDetail = $_.Exception
        while ($errorDetail.InnerException) { $errorDetail = $errorDetail.InnerException }
        $txtRdUnifiStatus.Text = "UniFi check failed: $($errorDetail.Message) Check the local URL, API key and certificate."
    } finally { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() }
}
$btnRdUnifi.Add_Click({ Start-ReaderUnifi })
$btnRdUnifiLocal.Add_Click({ Start-ReaderUnifiDetection 'Local' })
$btnRdUnifiCert.Add_Click({ Start-ReaderUnifiDetection 'Certificate' })
$txtRdUnifiUrl.Add_PreviewTextInput({
    if ($txtRdUnifiUrl.SelectionStart -lt 8) {
        $end = $txtRdUnifiUrl.SelectionStart + $txtRdUnifiUrl.SelectionLength
        $txtRdUnifiUrl.Select(8, [Math]::Max(0, $end - 8))
    }
})
$txtRdUnifiUrl.Add_PreviewKeyDown({
    if ($_.Key -in @('Back', 'Delete')) {
        $start = $txtRdUnifiUrl.SelectionStart
        $length = $txtRdUnifiUrl.SelectionLength
        if ($length -gt 0 -and $start -lt 8) {
            $end = $start + $length
            $txtRdUnifiUrl.Select(8, [Math]::Max(0, $end - 8))
            if ($end -le 8) { $_.Handled = $true }
        } elseif ($length -eq 0 -and (($start -le 8 -and $_.Key -eq 'Back') -or ($start -lt 8 -and $_.Key -eq 'Delete'))) {
            $_.Handled = $true
        }
    }
})
$txtRdUnifiUrl.Add_TextChanged({
    $prefix = 'https://'
    $text = $txtRdUnifiUrl.Text
    if (-not $text.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        $caret = $txtRdUnifiUrl.CaretIndex
        $txtRdUnifiUrl.Text = $prefix + $text
        $txtRdUnifiUrl.CaretIndex = [Math]::Min($txtRdUnifiUrl.Text.Length, $caret + $prefix.Length)
    } elseif ($text.StartsWith($prefix + $prefix, [StringComparison]::OrdinalIgnoreCase)) {
        $caret = $txtRdUnifiUrl.CaretIndex
        $txtRdUnifiUrl.Text = $text.Substring($prefix.Length)
        $txtRdUnifiUrl.CaretIndex = [Math]::Max(0, $caret - $prefix.Length)
    }
    $savedOrigin = [string]$script:UnifiConfig['CertificateOrigin']
    $savedPin = [string]$script:UnifiConfig['CertificateSha256']
    $currentOrigin = ''
    try { $currentOrigin = Get-ReaderUnifiOrigin $txtRdUnifiUrl.Text } catch {}
    if ($savedPin -and $txtRdUnifiCert.Text -eq $savedPin -and $currentOrigin -ne $savedOrigin) { $txtRdUnifiCert.Text = '' }
    elseif ($savedPin -and $currentOrigin -eq $savedOrigin -and -not $txtRdUnifiCert.Text) { $txtRdUnifiCert.Text = $savedPin }
})
if ($script:UnifiConfig['CertificateOrigin'] -and $script:UnifiConfig['CertificateSha256']) {
    $txtRdUnifiUrl.Text = [string]$script:UnifiConfig['CertificateOrigin']
}
$btnRdRefresh.Add_Click({ Start-ReaderLoad })
$btnRdCopy.Add_Click({
    try { [System.Windows.Clipboard]::SetText((Get-ReaderTabText)); Set-RdStatus 'Counts and list copied to clipboard (pastes into Excel).' '#A6E3A1' }
    catch { Set-RdStatus "Copy failed: $($_.Exception.Message)" '#F38BA8' }
})
$txtRdSearch.Add_TextChanged({ Update-ReaderList })
$chkRdRetired.Add_Click({ Update-ReaderList })
$btnRdAll.Add_Click({ Set-ReaderType 'All' })
$btnRdSts.Add_Click({ Set-ReaderType 'STS' })
$btnRdStp.Add_Click({ Set-ReaderType 'STP' })
# ------------------------------------------------------------
# ACCESS POINTS TAB (ping-based)
# Rescan Range pings every address in the AP range; the timer re-pings the APs already found.
# APs found before are remembered (config.json), so one that is down shows as Offline instead of disappearing.
# ------------------------------------------------------------
$dgAps.ItemsSource = $script:ApList
$script:ApScript = {
    param($ips, $lookupNames)
    $probes = @()
    foreach ($ip in $ips) {
        $p = @{ Ip = $ip; Task = $null }
        try { $p.Task = (New-Object System.Net.NetworkInformation.Ping).SendPingAsync($ip, 1500) } catch {}
        $probes += $p
    }
    $tasks = @($probes | Where-Object { $_.Task } | ForEach-Object { $_.Task })
    if ($tasks.Count -gt 0) { try { [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$tasks, 4000) } catch {} }
    $out = @()
    foreach ($p in $probes) {
        $ok = $false; $ms = $null
        if ($p.Task -and $p.Task.Status -eq 'RanToCompletion' -and $p.Task.Result.Status -eq 'Success') { $ok = $true; $ms = [int]$p.Task.Result.RoundtripTime }
        $out += @{ Ip = $p.Ip; Ok = $ok; Ms = $ms; Name = '' }
    }
    if ($lookupNames) {
        $dns = @{}
        foreach ($o in $out) { if ($o.Ok) { try { $dns[$o.Ip] = [System.Net.Dns]::GetHostEntryAsync($o.Ip) } catch {} } }
        if ($dns.Count -gt 0) { try { [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($dns.Values), 3000) } catch {} }
        foreach ($o in $out) {
            $t = $dns[$o.Ip]
            if ($t -and $t.Status -eq 'RanToCompletion') { $hn = [string]$t.Result.HostName; if ($hn -and $hn -ne $o.Ip) { $o.Name = $hn } }
        }
    }
    foreach ($o in $out) { [PSCustomObject]$o }
}
function ConvertTo-IpNumber([string]$ip) {
    $a = $null
    if (-not [System.Net.IPAddress]::TryParse($ip, [ref]$a) -or $a.AddressFamily -ne 'InterNetwork') { return $null }
    $b = $a.GetAddressBytes()
    return ([long]$b[0] -shl 24) -bor ([long]$b[1] -shl 16) -bor ([long]$b[2] -shl 8) -bor [long]$b[3]
}
function ConvertFrom-IpNumber([long]$n) { '{0}.{1}.{2}.{3}' -f (($n -shr 24) -band 255), (($n -shr 16) -band 255), (($n -shr 8) -band 255), ($n -band 255) }
function Get-ApRangeIps {
    $a = ConvertTo-IpNumber $script:ApConfig['RangeStart']; $b = ConvertTo-IpNumber $script:ApConfig['RangeEnd']
    if ($null -eq $a -or $null -eq $b -or $b -lt $a) { return @() }
    $list = @(); for ($n = $a; $n -le $b; $n++) { $list += (ConvertFrom-IpNumber $n) }
    return $list
}
function Set-ApStatus([string]$text, [string]$hex) { $txtApStatus.Text = $text; $txtApStatus.Foreground = ColorBrush $hex }
function Start-ApJob([bool]$FullScan) {
    if ($script:ApJob) { return }
    $ips = @($script:ApList | ForEach-Object { [string]$_.Ip })
    if ($FullScan) { $ips = @(@(Get-ApRangeIps) + $ips | Select-Object -Unique) }
    if ($ips.Count -eq 0) { Set-ApStatus 'Nothing to ping yet - click Rescan Range.' '#F9E2AF'; return }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:ApScript.ToString()).AddArgument([string[]]$ips).AddArgument($FullScan)
        $script:ApJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Full = $FullScan }
        $btnApScan.IsEnabled = $false; $btnApPing.IsEnabled = $false
        if ($FullScan) { Set-ApStatus ("Scanning {0} - {1} ({2} addresses)..." -f $script:ApConfig['RangeStart'], $script:ApConfig['RangeEnd'], $ips.Count) '#89B4FA' }
    } catch {
        $script:ApJob = $null
        $btnApScan.IsEnabled = $true; $btnApPing.IsEnabled = $true
        Set-ApStatus "Could not start: $($_.Exception.Message)" '#F38BA8'
    }
}
function Complete-ApJob {
    $job = $script:ApJob
    $script:ApJob = $null
    $btnApScan.IsEnabled = $true; $btnApPing.IsEnabled = $true
    $res = @()
    try     { $res = @($job.PS.EndInvoke($job.Handle)) }
    catch   { Set-ApStatus "Ping failed: $($_.Exception.Message)" '#F38BA8'; return }
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    $now = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    $byIp = @{}; foreach ($a in $script:ApList) { $byIp[[string]$a.Ip] = $a }
    $added = 0; $needSave = $false
    foreach ($r in $res) {
        $ap = $byIp[[string]$r.Ip]
        if (-not $ap) {
            if (-not $r.Ok) { continue }                               # empty address in the range
            $ap = New-ApObject ([string]$r.Ip) ([string]$r.Name) $now
            $script:ApList.Add($ap); $byIp[[string]$r.Ip] = $ap
            $added++; $needSave = $true
            if ($job.Full -and $script:ApScanned) { Add-HistoryEntry -ServiceName "AP $($r.Ip)" -Group 'Access Point' -OldStatus '' -NewStatus 'Found' -Note 'New AP answered in the range scan' }
        }
        if ($r.Name -and -not $ap.Name) { $ap.Name = [string]$r.Name; $needSave = $true }
        $new = 'Offline'; if ($r.Ok) { $new = 'Online' }
        if ($ap.Status -ne $new) {
            if ($ap.Status -in @('Online', 'Offline')) {
                $label = [string]$ap.Ip; if ($ap.Name) { $label += " ($($ap.Name))" }
                Add-HistoryEntry -ServiceName "AP $label" -Group 'Access Point' -OldStatus $ap.Status -NewStatus $new -Note ''
            }
            $ap.Status = $new
            $ap.Since  = $now
        }
        if ($r.Ok) { $ap.Ms = "$($r.Ms) ms"; $ap.LastSeen = $now } else { $ap.Ms = '' }
    }
    if ($job.Full) { $script:ApScanned = $true }
    $dgAps.Items.Refresh()
    Update-ApCounts
    if ($needSave) { Save-AllConfig }
    $when = (Get-Date).ToString('HH:mm:ss')
    if ($job.Full) { Set-ApStatus ("Range scanned at {0}. {1} AP(s) found, {2} new." -f $when, $script:ApList.Count, $added) '#A6E3A1' }
    else           { Set-ApStatus ("Pinged at {0}. Next ping in {1}." -f $when, (Format-Countdown $script:ApConfig['PingSecs'])) '#A6E3A1' }
}
function Update-ApCounts {
    $txtApTotal.Text   = [string]$script:ApList.Count
    $txtApOnline.Text  = [string]@($script:ApList | Where-Object { $_.Status -eq 'Online' }).Count
    $txtApOffline.Text = [string]@($script:ApList | Where-Object { $_.Status -eq 'Offline' }).Count
    $txtApRange.Text   = "range $($script:ApConfig['RangeStart']) - $($script:ApConfig['RangeEnd'])"
}
function Initialize-ApUi {
    $txtApFrom.Text  = [string]$script:ApConfig['RangeStart']
    $txtApTo.Text    = [string]$script:ApConfig['RangeEnd']
    $txtApEvery.Text = [string]$script:ApConfig['PingSecs']
    $txtApUrl.Text   = [string]$script:ApConfig['UnifiUrl']
    Update-ApCounts
}
$btnApSave.Add_Click({
    $f = $txtApFrom.Text.Trim(); $t = $txtApTo.Text.Trim(); $v = 0; $u = $txtApUrl.Text.Trim()
    $a = ConvertTo-IpNumber $f; $b = ConvertTo-IpNumber $t
    if ($null -eq $a -or $null -eq $b) { Set-ApStatus 'Range: enter two IPv4 addresses, e.g. 10.10.8.2 and 10.10.8.254.' '#F38BA8'; return }
    if ($b -lt $a)        { Set-ApStatus 'Range: the second address must be after the first.' '#F38BA8'; return }
    if (($b - $a) -ge 1024) { Set-ApStatus 'Range: 1024 addresses at most.' '#F38BA8'; return }
    if (-not [int]::TryParse($txtApEvery.Text.Trim(), [ref]$v) -or $v -lt 15 -or $v -gt 3600) { Set-ApStatus 'Ping every: 15 to 3600 seconds.' '#F38BA8'; return }
    if ($u -and $u -notmatch '^https?://[^\s"]+$') { Set-ApStatus 'UniFi address must start with https:// or http://' '#F38BA8'; return }
    $changed = ($f -ne $script:ApConfig['RangeStart'] -or $t -ne $script:ApConfig['RangeEnd'])
    $script:ApConfig['RangeStart'] = $f; $script:ApConfig['RangeEnd'] = $t
    $script:ApConfig['PingSecs'] = $v; $script:ApConfig['UnifiUrl'] = $u
    $script:ApCountdown = $v
    Save-AllConfig
    Initialize-ApUi
    Set-ApStatus ("Saved at {0}." -f (Get-Date).ToString('HH:mm:ss')) '#A6E3A1'
    if ($changed) { Start-ApJob $true }
})
$btnApScan.Add_Click({ Start-ApJob $true })
$btnApPing.Add_Click({ $script:ApCountdown = [int]$script:ApConfig['PingSecs']; Start-ApJob $false })
# Open UniFi: start the UniFi Network app on this server if it is not running, wait until it answers,
# then open the UniFi address. Waiting runs in the background so the dashboard does not freeze.
$script:UnifiJob = $null
function Get-UnifiPort([string]$Url) {
    $port = 8443   # UniFi Network default
    try {
        $x = [uri]$Url
        if ($x.Host -in @('localhost', '127.0.0.1', $env:COMPUTERNAME) -and -not $x.IsDefaultPort) { $port = $x.Port }
    } catch {}
    return $port
}
function Test-UnifiUp([int]$Port) {
    $tc = New-Object System.Net.Sockets.TcpClient
    try { $t = $tc.ConnectAsync('127.0.0.1', $Port); return ($t.Wait(1000) -and $tc.Connected) } catch { return $false } finally { $tc.Close() }
}
# Returns 'service', 'app' or '' (not found)
function Start-UnifiApp {
    $svc = Get-Service -Name 'UniFi' -ErrorAction SilentlyContinue      # installed as a Windows service
    if ($svc) { if ($svc.Status -ne 'Running') { Start-Service -Name 'UniFi' -ErrorAction Stop }; return 'service' }
    $dirs = @("$env:ProgramData\Microsoft\Windows\Start Menu\Programs", "$env:APPDATA\Microsoft\Windows\Start Menu\Programs",
              [Environment]::GetFolderPath('CommonDesktopDirectory'), [Environment]::GetFolderPath('Desktop'))
    $lnk = $dirs | Where-Object { $_ -and (Test-Path -LiteralPath $_) } |
           ForEach-Object { Get-ChildItem -LiteralPath $_ -Filter 'UniFi*.lnk' -Recurse -Depth 2 -ErrorAction SilentlyContinue } |
           Select-Object -First 1
    if ($lnk) { Start-Process -FilePath $lnk.FullName; return 'app' }
    return ''
}
$script:UnifiWaitScript = {
    param($port, $secs)
    $end = (Get-Date).AddSeconds($secs)
    while ((Get-Date) -lt $end) {
        $tc = New-Object System.Net.Sockets.TcpClient
        try { $t = $tc.ConnectAsync('127.0.0.1', $port); if ($t.Wait(1000) -and $tc.Connected) { return $true } } catch {} finally { $tc.Close() }
        Start-Sleep -Seconds 2
    }
    return $false
}
$btnApUnifi.Add_Click({
    $u = [string]$script:ApConfig['UnifiUrl']
    if (-not $u) { Set-ApStatus 'Enter the UniFi address below and click Save first.' '#F9E2AF'; return }
    if ($script:UnifiJob) { Set-ApStatus 'Still waiting for UniFi to start...' '#89B4FA'; return }
    $port = Get-UnifiPort $u
    if (Test-UnifiUp $port) { Start-Process $u; Set-ApStatus 'UniFi is running - opened it in your browser.' '#A6E3A1'; return }
    $how = ''
    try { $how = Start-UnifiApp } catch { Set-ApStatus "Could not start UniFi: $($_.Exception.Message)" '#F38BA8'; return }
    if (-not $how) { Start-Process $u; Set-ApStatus 'UniFi app not found on this server - opened the address only.' '#F9E2AF'; return }
    try {
        $rs = [runspacefactory]::CreateRunspace(); $rs.Open()
        $ps = [powershell]::Create(); $ps.Runspace = $rs
        [void]$ps.AddScript($script:UnifiWaitScript.ToString()).AddArgument($port).AddArgument(120)
        $script:UnifiJob = @{ PS = $ps; RS = $rs; Handle = $ps.BeginInvoke(); Url = $u }
        Set-ApStatus 'Starting the UniFi app - your browser opens when it is ready (up to 2 minutes)...' '#89B4FA'
    } catch {
        $script:UnifiJob = $null
        Start-Process $u
        Set-ApStatus "Started UniFi but could not wait for it: $($_.Exception.Message)" '#F9E2AF'
    }
})

# FileZilla Server Admin Interface
$btnApFileZilla.Add_Click({
    $fzExePath = $null
    # Look for FileZilla Server Admin Interface in common locations
    $fzPaths = @(
        'C:\Program Files\FileZilla Server\FileZilla Server Interface.exe'
        'C:\Program Files (x86)\FileZilla Server\FileZilla Server Interface.exe'
        'C:\Program Files\FileZilla Server\filezillaserver-interface.exe'
        'C:\Program Files (x86)\FileZilla Server\filezillaserver-interface.exe'
    )
    
    foreach ($path in $fzPaths) {
        if (Test-Path $path) {
            $fzExePath = $path
            break
        }
    }
    
    if ($fzExePath) {
        try {
            Start-Process -FilePath $fzExePath
            Set-ApStatus 'FileZilla Server Admin interface opened successfully.' '#A6E3A1'
        } catch {
            Set-ApStatus "Error opening FileZilla: $($_.Exception.Message)" '#F38BA8'
        }
    } else {
        Set-ApStatus 'FileZilla Server Admin interface not found. Is FileZilla Server installed?' '#F38BA8'
    }
})


function Complete-UnifiWait {
    $job = $script:UnifiJob
    $script:UnifiJob = $null
    $ok = $false
    try     { $ok = [bool](@($job.PS.EndInvoke($job.Handle)) | Select-Object -Last 1) } catch {}
    finally { try { $job.PS.Dispose(); $job.RS.Close(); $job.RS.Dispose() } catch {} }
    if ($ok) { Start-Process $job.Url; Set-ApStatus 'UniFi started - opened it in your browser.' '#A6E3A1' }
    else     { Set-ApStatus 'UniFi did not answer within 2 minutes. Check the UniFi window on this server, then click Open UniFi again.' '#F38BA8' }
}
$btnApPingWin.Add_Click({
    $ap = $dgAps.SelectedItem
    if (-not $ap) { Set-ApStatus 'Select an AP first.' '#F9E2AF'; return }
    Start-Process -FilePath 'cmd.exe' -ArgumentList "/k ping -t $($ap.Ip)"
})
$btnApForget.Add_Click({
    $ap = $dgAps.SelectedItem
    if (-not $ap) { Set-ApStatus 'Select an AP first.' '#F9E2AF'; return }
    $ans = [System.Windows.MessageBox]::Show("Forget AP $($ap.Ip)?`r`nIt will come back if it answers the next range scan.", 'Forget AP', 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }
    [void]$script:ApList.Remove($ap)
    Save-AllConfig
    Update-ApCounts
    Set-ApStatus "Forgot $($ap.Ip)." '#6C7086'
})
$btnApCopy.Add_Click({
    $lines = @(
        "Server: $env:COMPUTERNAME   AP range: $($script:ApConfig['RangeStart']) - $($script:ApConfig['RangeEnd'])",
        "Access points: $($txtApTotal.Text)   Online: $($txtApOnline.Text)   Offline: $($txtApOffline.Text)",
        "",
        (@('Status', 'IP', 'Name', 'Ping', 'Last seen', 'Since') -join "`t")
    )
    foreach ($a in @($script:ApList | Sort-Object SortKey)) { $lines += (@($a.Status, $a.Ip, $a.Name, $a.Ms, $a.LastSeen, $a.Since) -join "`t") }
    try { [System.Windows.Clipboard]::SetText(($lines -join "`r`n")); Set-ApStatus 'AP list copied to clipboard (pastes into Excel).' '#A6E3A1' }
    catch { Set-ApStatus "Copy failed: $($_.Exception.Message)" '#F38BA8' }
})
# ------------------------------------------------------------
# TIMER
# ------------------------------------------------------------
$script:Timer = New-Object System.Windows.Threading.DispatcherTimer
$script:Timer.Interval = [TimeSpan]::FromSeconds(1)
$script:Timer.Add_Tick({
    foreach ($name in @($script:ServiceRecoveryJobs.Keys)) {
        if ($script:ServiceRecoveryJobs[$name].Handle.IsCompleted) { Complete-ServiceRecovery $name }
    }
    if ($script:DeviceScan -and $script:DeviceScan.Handle.IsCompleted) { Complete-DeviceScan }
    if ($script:DiscoverScan -and $script:DiscoverScan.Handle.IsCompleted) { Complete-DiscoverScan }
    if ($script:UpdateScan -and $script:UpdateScan.Handle.IsCompleted) { Complete-UpdateCheck }
    if ($script:SnapshotJob -and $script:SnapshotJob.Handle.IsCompleted) { Complete-Snapshot }
    if ($script:RemoteJob   -and $script:RemoteJob.Handle.IsCompleted)   { Complete-RemoteJob }
    if ($script:RemoteAdminJob -and $script:RemoteAdminJob.Handle.IsCompleted) { Complete-RemoteAdminTask }
    if ($script:DbVerJob    -and $script:DbVerJob.Handle.IsCompleted)    { Complete-DbVersionCheck }
    if ($script:SqlJob      -and $script:SqlJob.Handle.IsCompleted)      { Complete-SqlCheck }
    if ($script:LogJob      -and $script:LogJob.Handle.IsCompleted)      { Complete-LogOperation }
    if ($script:SqlMaintenanceJob -and $script:SqlMaintenanceJob.Handle.IsCompleted) { Complete-SqlMaintenance }
    if ($script:LoginJob    -and $script:LoginJob.Handle.IsCompleted)    { Complete-LoginJob }
    if ($script:ReaderJob   -and $script:ReaderJob.Handle.IsCompleted)   { Complete-ReaderLoad }
    if ($script:RdPingJob   -and $script:RdPingJob.Handle.IsCompleted)   { Complete-ReaderPing }
    if ($script:RdUnifiJob  -and $script:RdUnifiJob.Handle.IsCompleted)  { Complete-ReaderUnifi }
    if ($script:RdUnifiDetectJob -and $script:RdUnifiDetectJob.Handle.IsCompleted) { Complete-ReaderUnifiDetection }
    if ($script:RdpJob      -and $script:RdpJob.Handle.IsCompleted)      { Complete-RdpConnect }
    if ($script:UnifiJob    -and $script:UnifiJob.Handle.IsCompleted)    { Complete-UnifiWait }
    if ($script:SsJob       -and $script:SsJob.Handle.IsCompleted)       { Complete-StationSnapshot }
    if ($script:ApJob       -and $script:ApJob.Handle.IsCompleted)       { Complete-ApJob }
    $script:ApCountdown--
    if ($script:ApCountdown -le 0) {
        $script:ApCountdown = [int]$script:ApConfig['PingSecs']
        if ($script:ApList.Count -gt 0) { Start-ApJob $false }
    }
    $swLine = $null; $swAny = $false
    while ($script:SwLog.TryDequeue([ref]$swLine)) { $txtSwLog.AppendText($swLine + "`r`n"); $swAny = $true }
    if ($swAny) { $txtSwLog.ScrollToEnd() }
    if ($script:SwJob       -and $script:SwJob.Handle.IsCompleted)       { Complete-SoftwareJob }
    if ((-not $script:DbVerJob) -and (((Get-Date) - $script:LastDbVerCheck).TotalMinutes -ge $script:DbVerMinutes)) { Start-DbVersionCheck }
    if ((-not $script:SqlJob) -and (((Get-Date) - $script:LastSqlCheck).TotalHours -ge $script:SqlCheckHours)) { Start-SqlCheck }
    if ((-not $script:UpdateScan) -and $script:UpdateConfig['AutoCheck'] -and ([string]$script:UpdateConfig['Repo']) -and (((Get-Date) - $script:LastUpdateCheck).TotalHours -ge 6)) {
        Start-UpdateCheck ([bool]$script:UpdateConfig['AutoInstall'])
    }
    if ([datetime]::Now -ge $script:NextServiceRefresh) {
        Set-StatusColor 'Updating'
        Set-TrayIconColor 'Updating'
        $statusBar.Text = "Refreshing services..."
        Update-AllServices
    }
    $script:DeviceCountdown--
    if ($script:DeviceCountdown -le 0) {
        $script:DeviceCountdown = $script:DeviceSecs
        [void](Start-DeviceScan)
    }
    if ($statStopped.Text -ne '0') {
        Set-StatusColor 'Warning'
        Set-TrayIconColor 'Warning'
    }
    elseif ($statOther.Text -ne '0') {
        Set-StatusColor 'Error'
        Set-TrayIconColor 'Error'
    }
    else {
        Set-StatusColor 'Healthy'
        Set-TrayIconColor 'Healthy'
    }
})
# ------------------------------------------------------------
# INITIALIZE UI
# ------------------------------------------------------------
Remove-OldHistoryLogs
Load-History
Invoke-EventsRefresh
Build-ServiceRows
Apply-Filter 'All'
Update-AllServices
[void](Start-DeviceScan)
Set-StatusColor 'Healthy'
Set-TrayIconColor 'Healthy'
$statusBar.Text       = "Dashboard ready."
$statusBarRight.Text  = "Last scan: $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))"
Initialize-SnapshotUi
Initialize-LogTabs
Start-DbVersionCheck
Initialize-ApUi
if ($script:ApList.Count -gt 0) { Start-ApJob $false } else { Start-ApJob $true }   # first run finds the APs
[void](Remove-OldSnapshots)
$script:Timer.Start()
# ------------------------------------------------------------
# SHOW WINDOW
# ------------------------------------------------------------
$window.ShowDialog() | Out-Null

