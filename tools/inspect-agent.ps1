param([Parameter(Mandatory=$true)][string]$ProcessName)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$found=@(Get-Process -Name $ProcessName -ErrorAction Stop | Where-Object {$_.MainWindowHandle -ne [IntPtr]::Zero})
if($found.Count -ne 1){throw 'Expected exactly one visible main window; inspect one client at a time.'}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($found[0].MainWindowHandle)
$allowed=@('ControlType.Button','ControlType.Edit','ControlType.ComboBox','ControlType.Menu','ControlType.MenuItem')
$rows=@(foreach($element in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)){
    $info=$element.Current
    if($info.IsOffscreen -or $info.IsPassword -or $info.ControlType.ProgrammaticName -notin $allowed){continue}
    [pscustomobject]@{type=$info.ControlType.ProgrammaticName;name=$info.Name;automationId=$info.AutomationId;enabled=$info.IsEnabled;patterns=@($element.GetSupportedPatterns()|ForEach-Object {$_.ProgrammaticName})}
})
$rows|ConvertTo-Json -Depth 4
