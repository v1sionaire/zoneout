# Starts the built app on Windows and clicks through it. No headset is needed.
param([string]$App, [string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
New-Item -ItemType Directory -Force $Output | Out-Null
$App = Resolve-Path $App
$Output = Resolve-Path $Output
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Check($what, $ok) { if ($ok) { "ok    $what" } else { throw "FAILED: $what" } }

function Wait-For($what, [scriptblock]$find) {
    foreach ($i in 1..60) { $found = & $find; if ($found) { return $found }; Start-Sleep -Milliseconds 250 }
    Save-Screen 'failure'
    throw "Timed out waiting for $what"
}

function Find-Element($root, $name) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}

function Find-Window($name) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $condition)
}

function Save-Screen($name) {
    $area = [Windows.Forms.SystemInformation]::VirtualScreen
    $image = [Drawing.Bitmap]::new($area.Width, $area.Height)
    [Drawing.Graphics]::FromImage($image).CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $image.Save("$Output\$name.png")
}

$snapshots = Start-Process $App -ArgumentList '--snapshots', "`"$Output`"" -PassThru
Check 'renders every screen' ($snapshots.WaitForExit(60000) -and $snapshots.ExitCode -eq 0)

$first = Start-Process $App -PassThru
$flyout = Wait-For 'the flyout' { Find-Window 'ZoneOut' }
Check 'says that no transceiver is plugged in' (Wait-For 'the message' { Find-Element $flyout 'No transceiver found' })
Start-Sleep 1
Save-Screen 'screen-flyout'

$second = Start-Process $App -PassThru
Check 'a second copy hands over to the first and exits' ($second.WaitForExit(15000) -and -not $first.HasExited)

$flyout = Wait-For 'the flyout' { Find-Window 'ZoneOut' }
(Find-Element $flyout 'Settings').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
$settings = Wait-For 'the settings window' { Find-Window 'ZoneOut settings' }
Start-Sleep 1
Save-Screen 'screen-settings'

$condition = [Windows.Automation.AndCondition]::new(
    [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Start when you sign in'),
    [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::CheckBox))
$toggle = $settings.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
Check 'start at sign-in is off at first' ($toggle.Current.ToggleState -eq 'Off')
$toggle.Toggle()
$command = Wait-For 'the startup entry' { (Get-ItemProperty $run).ZoneOut }
Check "start at sign-in is recorded: $command" ($command -eq "`"$App`" --background" -and $toggle.Current.ToggleState -eq 'On')
$toggle.Toggle()
Start-Sleep 1
Check 'start at sign-in is removed again' (-not (Get-ItemProperty $run).ZoneOut)

$first.Kill(); $first.WaitForExit()
$background = Start-Process $App -ArgumentList '--background' -PassThru
Start-Sleep 5
Check 'starts quietly at sign-in' (-not $background.HasExited -and -not (Find-Window 'ZoneOut'))
$background.Kill()
