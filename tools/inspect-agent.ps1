param(
    [Parameter(Mandatory=$true)][string]$ProcessName,
    [switch]$Picker,
    [ValidateRange(0,60)][int]$DelaySeconds = 0
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
if ($DelaySeconds) { Start-Sleep -Seconds $DelaySeconds }
$found=@(Get-Process -Name $ProcessName -ErrorAction Stop | Where-Object {$_.MainWindowHandle -ne [IntPtr]::Zero})
if($found.Count -ne 1){throw 'Expected exactly one visible main window; inspect one client at a time.'}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($found[0].MainWindowHandle)
$allowed=@('ControlType.Button','ControlType.Edit','ControlType.ComboBox','ControlType.Menu','ControlType.MenuItem')
if ($Picker) {
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $node = [System.Windows.Automation.AutomationElement]::FocusedElement
    $scope = $null
    while ($null -ne $node -and ![System.Windows.Automation.Automation]::Compare($node,$root)) {
        if (!$scope -and !$node.Current.IsOffscreen -and $node.Current.ControlType.ProgrammaticName -in @('ControlType.Menu','ControlType.Window')) {
            $scope = $node
        }
        $node = $walker.GetParent($node)
    }
    if (!$node -or !$scope) { throw 'Focus must be inside a project menu or popup of the specified client.' }
    $root = $scope
    $allowed += @('ControlType.ListItem','ControlType.CheckBox','ControlType.RadioButton')
}
$rows=@(foreach($element in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)){
    $info=$element.Current
    if(($info.IsOffscreen -and !$Picker) -or $info.IsPassword -or $info.ControlType.ProgrammaticName -notin $allowed){continue}
    [pscustomobject]@{type=$info.ControlType.ProgrammaticName;name=$info.Name;automationId=$info.AutomationId;enabled=$info.IsEnabled;offscreen=$info.IsOffscreen;patterns=@($element.GetSupportedPatterns()|ForEach-Object {$_.ProgrammaticName})}
})
$rows|ConvertTo-Json -Depth 4
