# Redraws the panel pictures in the README from the real panel, using made-up apps.
# Run with Windows PowerShell: powershell -STA -ExecutionPolicy Bypass -File docs\make-pictures.ps1
$ErrorActionPreference = 'Stop'
# Without this, the pictures come out blank while the PC is locked or disconnected.
[AppContext]::SetSwitch('Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable', $true)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
[Windows.Media.RenderOptions]::ProcessRenderMode = 'SoftwareOnly'
$root = Split-Path $PSScriptRoot
$app = [Reflection.Assembly]::LoadFrom("$root\publish\StayDocked.exe")
$any = [Reflection.BindingFlags]'Instance,Static,Public,NonPublic'
function Get-AppType($name) { $app.GetType("StayDocked.$name", $true) }

function New-AppIcon([string]$color, [string]$shape) {
    $group = [Windows.Media.DrawingGroup]::new()
    $tile = [Windows.Media.RectangleGeometry]::new([Windows.Rect]::new(0, 0, 32, 32), 7, 7)
    $fill = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($color))
    $group.Children.Add([Windows.Media.GeometryDrawing]::new($fill, $null, $tile))
    $group.Children.Add([Windows.Media.GeometryDrawing]::new([Windows.Media.Brushes]::White, $null, [Windows.Media.Geometry]::Parse($shape)))
    [Windows.Media.DrawingImage]::new($group)
}

$openWindow = Get-AppType 'OpenWindow'
function New-Choice($name, $title, $icon) { $openWindow.GetConstructors($any)[0].Invoke(@([IntPtr]::Zero, $name, $title, $icon)) }
$chat = New-AppIcon '#6655DF' 'M8,8 H24 A2,2 0 0 1 26,10 V19 A2,2 0 0 1 24,21 H15 L10,26 V21 H8 A2,2 0 0 1 6,19 V10 A2,2 0 0 1 8,8 Z'
$notes = New-AppIcon '#E0912B' 'M9,8 H23 V11 H9 Z M9,14 H23 V17 H9 Z M9,20 H18 V23 H9 Z'
$music = New-AppIcon '#2F9E8F' 'M12,8 L24,6 V20 A3.500,3 0 1 1 21.500,17.200 V11 L14.500,12.200 V23 A3.500,3 0 1 1 12,20.200 Z'
$choices = [Array]::CreateInstance($openWindow, 3)
$choices[0] = New-Choice 'Chat' 'Weekend plans' $chat
$choices[1] = New-Choice 'Notes' 'Shopping list' $notes
$choices[2] = New-Choice 'Music' 'Now playing' $music

$settings = (Get-AppType 'Settings').GetMethod('Load', $any).Invoke($null, @([IO.Path]::Combine([IO.Path]::GetTempPath(), [Guid]::NewGuid().ToString())))
$dock = (Get-AppType 'DockController').GetConstructors($any)[0].Invoke(@($settings, [Action[string]] {}, $null))
$shortcuts = (Get-AppType 'Shortcuts').GetConstructors($any)[0].Invoke(@([IntPtr]::Zero, $settings))
$shortcuts.Dispose()
$panel = (Get-AppType 'PanelWindow').GetConstructors($any)[0].Invoke(@($dock, $settings, $shortcuts, $null))
if ($panel.GetType().GetProperty('UsesBackdrop', $any).GetValue($panel, $null)) {
    # The frosted version has no background of its own to draw, so use the plain card.
    $panel.GetType().GetMethod('DrawOwnCard', $any).Invoke($panel, $null)
}

function Set-Keys($name, $keys) {
    $row = $panel.FindName($name).Content.Children
    $row.Clear()
    foreach ($key in $keys) {
        $cap = [Windows.Controls.Border]::new()
        $cap.Style = $panel.FindResource('KeyCap')
        $cap.Child = [Windows.Controls.TextBlock]::new()
        $cap.Child.Text = $key
        $cap.Child.FontSize = 12
        $null = $row.Add($cap)
    }
}

function Set-Side($name, $on) {
    $side = $panel.FindName($name)
    $side.Tag = if ($on) { 'On' } else { $null }
    $side.Width = if ($on) { 78 } else { 38 }
}

try {
    $panel.FindName('Message').Visibility = 'Collapsed'
    $panel.FindName('Choices').ItemsSource = $choices
    $panel.FindName('PickerHint').Text = 'Maximized apps will stop at its edge.'
    $panel.FindName('DockedName').Text = 'Chat'
    $panel.FindName('DockedState').Text = 'Docked on the right'
    $panel.FindName('RightIcon').Source = $chat
    $panel.FindName('ScreenRow').Visibility = 'Collapsed'
    $panel.FindName('AlwaysText').Text = 'Always dock Chat'
    $panel.FindName('AlwaysSwitch').IsChecked = $true
    Set-Keys 'DockKeys' 'Ctrl', 'Alt', 'D'
    Set-Keys 'SwapKeys' 'Ctrl', 'Shift', 'Alt', 'D'
    Set-Side 'LeftSide' $false
    Set-Side 'RightSide' $true
    foreach ($dark in $false, $true) {
        (Get-AppType 'Theme').GetMethod('Apply', $any).Invoke($null, @($panel.Resources, $dark, $false))
        foreach ($docked in $false, $true) {
            $panel.FindName('Docked').Visibility = if ($docked) { 'Visible' } else { 'Collapsed' }
            $panel.FindName('Picker').Visibility = if ($docked) { 'Collapsed' } else { 'Visible' }
            $card = $panel.FindName('Card')
            $card.UseLayoutRounding = $false
            [Windows.Documents.TextElement]::SetFontFamily($card, $panel.FontFamily)
            [Windows.Documents.TextElement]::SetFontSize($card, 14)
            # The first pass loads the templates, so only the second gives the final height.
            foreach ($pass in 1, 2) {
                $card.InvalidateMeasure()
                $card.Measure([Windows.Size]::new(364, 1000))
                $card.Arrange([Windows.Rect]::new(0, 0, 364, $card.DesiredSize.Height))
                $card.UpdateLayout()
            }
            $image = [Windows.Media.Imaging.RenderTargetBitmap]::new(728, [int][Math]::Ceiling($card.DesiredSize.Height * 2), 192, 192, [Windows.Media.PixelFormats]::Pbgra32)
            $image.Render($card)
            $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
            $name = '{0}-{1}.png' -f $(if ($docked) { 'docked' } else { 'choose' }), $(if ($dark) { 'dark' } else { 'light' })
            $file = [IO.File]::Create("$PSScriptRoot\$name")
            $encoder.Save($file)
            $file.Close()
        }
    }
}
finally { $dock.Dispose() }
