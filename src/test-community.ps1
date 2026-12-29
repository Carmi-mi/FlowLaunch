param([string]$PackageDirectory, [string]$OutputDirectory, [switch]$PackageOnly)
$ErrorActionPreference = 'Stop'
if (-not $PackageDirectory) { $PackageDirectory = Join-Path $PSScriptRoot '../dist/FlowLaunch' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot '../test-output' }
$packageRoot = [IO.Path]::GetFullPath($PackageDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $packageRoot 'workflows.json') -Destination (Join-Path $output 'workflows.json') -Force
$originalHashes = @{}
foreach ($name in @('workflows.json','filling-presets.json')) {
    $path = Join-Path $env:LOCALAPPDATA ('BRAIN/ResearchDock/'+$name)
    if (Test-Path -LiteralPath $path) { $originalHashes[$path] = (Get-FileHash -LiteralPath $path).Hash }
}
$originalProcesses = @(Get-Process ResearchDock -ErrorAction SilentlyContinue)
$expected = @('FlowLaunch.exe','workflows.json','flowlaunch.ps1','README.md','API.md','NOTICE.txt','CLIENTS.md','AGENT-ADAPTER-GUIDE.md','AI-ADAPTER-PROMPT.md','SHA256SUMS.txt','01-workflow-wheel.png','02-prompt-editor.png','03-template-manager.png')
if (@(Compare-Object ($expected | Sort-Object) (Get-ChildItem -LiteralPath $packageRoot -Force | Select-Object -ExpandProperty Name | Sort-Object)).Count -ne 0) { throw 'Unexpected files in community package.' }
foreach ($line in Get-Content -LiteralPath (Join-Path $packageRoot 'SHA256SUMS.txt') -Encoding UTF8) {
    $match = [regex]::Match($line,'^([0-9a-f]{64})  (.+)$')
    if (-not $match.Success -or $match.Groups[2].Value -notin $expected) { throw 'Invalid package hash manifest.' }
    if ((Get-FileHash -LiteralPath (Join-Path $packageRoot $match.Groups[2].Value)).Hash.ToLowerInvariant() -ne $match.Groups[1].Value) { throw 'Package hash mismatch.' }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Join-Path (Split-Path -Parent $packageRoot) 'FlowLaunch.zip'))
try {
    $entries = @($archive.Entries | ForEach-Object { $_.FullName })
    $expectedEntries = @($expected | ForEach-Object { 'FlowLaunch/'+$_ })
    if (@(Compare-Object ($entries | Sort-Object) ($expectedEntries | Sort-Object)).Count -ne 0) { throw 'Unexpected files in community ZIP.' }
    foreach ($entry in $archive.Entries) {
        $stream = $entry.Open()
        try { $sha = [Security.Cryptography.SHA256]::Create(); try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-',''); } finally { $sha.Dispose() } } finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $packageRoot $entry.Name)).Hash) { throw 'ZIP and unpacked package differ.' }
    }
} finally { $archive.Dispose() }
foreach ($name in $expected | Where-Object { $_ -ne 'SHA256SUMS.txt' }) {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $packageRoot $name))
    $scan = [Text.Encoding]::UTF8.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
    if ($bytes.Length -gt 1) { $scan += [Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1) }
    $markers = @('D:\python\Lib\site-packages','C:\Users\','D:/PromptDock','29190','29200')
    if ($name -eq 'FlowLaunch.exe') { $markers += @('UnifiedDockWindow','CoreWebView2','Community') }
    foreach ($privateMarker in $markers) {
        if ($scan.IndexOf($privateMarker,[StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "Private path, excluded host or edition marker found in $name" }
    }
}
Write-Output 'PASS: explicit ZIP allowlist, all file hashes, no personal paths or excluded workspace dependencies.'
Add-Type -AssemblyName System.Drawing
foreach ($name in @('01-workflow-wheel.png','02-prompt-editor.png','03-template-manager.png')) {
    $image = [Drawing.Image]::FromFile((Join-Path $packageRoot $name))
    try { $minimum=if($name -eq '01-workflow-wheel.png'){140}else{280}; if ($image.Width -lt $minimum -or $image.Height -lt $minimum) { throw 'Invalid screenshot dimensions.' } } finally { $image.Dispose() }
}
Write-Output 'PASS: all three packaged interface screenshots load correctly.'

# Exercise the shipped script under the PowerShell included with Windows, not only this host.
$wrapperRoot = Join-Path $output ('wrapper-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $wrapperRoot -Force | Out-Null
$requestPath = Join-Path $wrapperRoot 'request.json'
$responsePath = Join-Path $wrapperRoot 'response.json'
[IO.File]::WriteAllText($requestPath,'{"action":"schema"}',(New-Object Text.UTF8Encoding $false))
$savedPromptData = $env:FLOWLAUNCH_PROMPTS_DATA_DIR
try {
    $env:FLOWLAUNCH_PROMPTS_DATA_DIR = Join-Path $wrapperRoot 'isolated profile'
    $shell = Join-Path $env:WINDIR 'System32/WindowsPowerShell/v1.0/powershell.exe'
    $wrapper = Join-Path $packageRoot 'flowlaunch.ps1'
    $wrapperProcess = Start-Process -FilePath $shell -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"'+$wrapper+'"'),'-RequestFile',('"'+$requestPath+'"'),'-ResponseFile',('"'+$responsePath+'"')) -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $wrapperRoot 'stdout.txt') -RedirectStandardError (Join-Path $wrapperRoot 'stderr.txt')
    if ($wrapperProcess.ExitCode -ne 0) { throw ('Packaged Windows PowerShell wrapper failed: ' + (Get-Content -LiteralPath (Join-Path $wrapperRoot 'stderr.txt') -Raw)) }
    $wrapped = Get-Content -LiteralPath $responsePath -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $wrapped.ok -or $wrapped.result.config -ne (Join-Path $env:FLOWLAUNCH_PROMPTS_DATA_DIR 'workflows.json')) { throw 'Packaged wrapper selected an incorrect profile.' }
} finally { $env:FLOWLAUNCH_PROMPTS_DATA_DIR = $savedPromptData }
Write-Output 'PASS: packaged API wrapper works in Windows PowerShell 5.1 with an isolated community profile.'
if ($PackageOnly) { return }

$testDataBefore = $env:FLOWLAUNCH_PROMPTS_DATA_DIR
$env:FLOWLAUNCH_PROMPTS_DATA_DIR = Join-Path $output 'test-profile'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$wpf = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/WPF'
$sources = @('CommunityProgram.cs','Program.cs','FlowProfile.cs','SphereGesture.cs','PromptWorkflows.cs','WorkflowStore.cs','WorkflowManager.cs','WorkflowApi.cs','TemplateVariables.cs','SharedVariables.cs','FillingPresets.cs','FlowTheme.cs','WorkflowWheel.cs','PromptComposer.cs','InlinePages.cs','NativeAgentDelivery.cs','ClientDelivery.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$arguments = @('/nologo','/codepage:65001','/target:exe','/platform:x64','/define:FLOWLAUNCH_COMMUNITY','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll',"/r:$wpf/UIAutomationClient.dll","/r:$wpf/UIAutomationTypes.dll","/r:$wpf/WindowsBase.dll",('/resource:'+(Join-Path $PSScriptRoot 'assets/flow-mark.png')+',FlowMark.png'),('/resource:'+(Join-Path $PSScriptRoot 'assets/flowlaunch.ico')+',FlowLaunch.ico'))
try {
    foreach ($test in @('CommunityTests','TaskbarIconTests','FlowLaunchTests','ClientDeliveryTests','OrdinaryConversationTests','WorkflowStoreTests','FillingPresetTests','SharedVariableTests','OptionalPreviewTests','SingleWindowTests','PageLayoutTests','VariableEditorTests','InlineManagementTests','UiConsistencyTests','ScrollSurfaceTests','FieldLayoutTests','TerminalThemeTests')) {
        $testExe = Join-Path $output ($test+'.exe')
        & $compiler @arguments ("/main:FlowLaunch."+$test) ("/out:"+$testExe) @sources (Join-Path $PSScriptRoot ($test+'.cs'))
        if ($LASTEXITCODE -ne 0) { throw "Community test build failed: $test" }
        if ($test -eq 'CommunityTests') { & $testExe (Join-Path $packageRoot 'FlowLaunch.exe') $output }
        elseif ($test -eq 'TaskbarIconTests') { & $testExe $output (Join-Path $packageRoot 'FlowLaunch.exe') }
        else { & $testExe $output }
        if ($LASTEXITCODE -ne 0) { throw "Community tests failed: $test" }
    }
} finally {
    $env:FLOWLAUNCH_PROMPTS_DATA_DIR = $testDataBefore
    foreach ($path in $originalHashes.Keys) { if ((Get-FileHash -LiteralPath $path).Hash -ne $originalHashes[$path]) { throw 'Full-edition configuration or presets unexpectedly changed.' } }
    foreach ($process in $originalProcesses) { if ($process.HasExited) { throw 'An existing full-edition process exited during community checks.' } }
}
Write-Output 'PASS: full-edition configuration, presets and running process preserved.'
