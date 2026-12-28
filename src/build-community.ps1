param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$sourceRoot = $PSScriptRoot
$workspaceRoot = [IO.Path]::GetFullPath((Join-Path $sourceRoot '../..'))
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $sourceRoot '../dist' }
$packageRoot = Join-Path $output 'FlowLaunch'
$communityRoot = Join-Path $sourceRoot 'community'
$screenshots = @('01-workflow-wheel.png','02-prompt-editor.png','03-template-manager.png')
$fileNames = @('FlowLaunch.exe','workflows.json','flowlaunch.ps1','README.md','API.md','NOTICE.txt','CLIENTS.md','AGENT-ADAPTER-GUIDE.md','AI-ADAPTER-PROMPT.md','SHA256SUMS.txt') + $screenshots
New-Item -ItemType Directory -Path $output, $packageRoot -Force | Out-Null
$unexpected = @(Get-ChildItem -LiteralPath $packageRoot -Force | Where-Object { $_.PSIsContainer -or $_.Name -notin $fileNames })
if ($unexpected.Count -gt 0) { throw 'Unexpected files in the release directory. Use an empty output directory to avoid packaging personal data.' }

# Generate the editable vector mark and dedicated Windows icon sizes.
$iconPath = Join-Path $output 'flowlaunch-build.ico'
$brandCompiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $brandCompiler /nologo /target:exe /r:System.Drawing.dll ('/out:'+(Join-Path $output 'brand-assets.exe')) (Join-Path $sourceRoot 'GenerateBrandAssets.cs')
if($LASTEXITCODE -ne 0){throw 'Brand artwork compiler failed'}
& (Join-Path $output 'brand-assets.exe') (Join-Path $sourceRoot 'assets') $iconPath
if($LASTEXITCODE -ne 0){throw 'Brand artwork generation failed'}
Copy-Item -LiteralPath $iconPath -Destination (Join-Path $sourceRoot 'assets/flowlaunch.ico') -Force
$crest = Join-Path $sourceRoot 'assets/flow-mark.png'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Build requires Windows x64 and .NET Framework 4.8.' }
$wpf = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/WPF'
$sources = @('CommunityProgram.cs','Program.cs','FlowProfile.cs','SphereGesture.cs','PromptWorkflows.cs','WorkflowStore.cs','WorkflowManager.cs','WorkflowApi.cs','TemplateVariables.cs','SharedVariables.cs','FillingPresets.cs','FlowTheme.cs','WorkflowWheel.cs','PromptComposer.cs','InlinePages.cs','NativeAgentDelivery.cs','ClientDelivery.cs') | ForEach-Object { Join-Path $sourceRoot $_ }
$exePath = Join-Path $packageRoot 'FlowLaunch.exe'
$arguments = @('/nologo','/codepage:65001','/target:winexe','/platform:x64','/optimize+','/define:FLOWLAUNCH_COMMUNITY','/main:FlowLaunch.PromptToolProgram',('/win32icon:'+$iconPath),'/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll',"/r:$wpf/UIAutomationClient.dll","/r:$wpf/UIAutomationTypes.dll","/r:$wpf/WindowsBase.dll",('/resource:'+$crest+',FlowMark.png'),('/resource:'+$iconPath+',FlowLaunch.ico'),('/out:'+$exePath))
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw 'FlowLaunch build failed.' }
foreach ($name in @('workflows.json','flowlaunch.ps1','README.md','API.md')) {
    $source = Join-Path $communityRoot $name
    $target = Join-Path $packageRoot $name
    # Windows PowerShell 5.1 requires the BOM to parse UTF-8 scripts containing Chinese.
    if ($name -like '*.ps1') { [IO.File]::WriteAllText($target,[IO.File]::ReadAllText($source,[Text.Encoding]::UTF8),(New-Object Text.UTF8Encoding $true)) }
    else { Copy-Item -LiteralPath $source -Destination $target -Force }
}
foreach ($doc in @('CLIENTS.md','AGENT-ADAPTER-GUIDE.md','AI-ADAPTER-PROMPT.md')) { Copy-Item -LiteralPath (Join-Path $sourceRoot $doc) -Destination (Join-Path $packageRoot $doc) -Force }
$notice = (Get-Content -LiteralPath (Join-Path $sourceRoot 'PromptDock-NOTICE.txt') -Encoding UTF8 | Where-Object { $_ -notmatch '^Local reference:' }) -join "`r`n"
[IO.File]::WriteAllText((Join-Path $packageRoot 'NOTICE.txt'),$notice,(New-Object Text.UTF8Encoding $false))
# Render the built application with generic sample inputs and isolated profile files.
$captureExe=Join-Path $output 'CaptureScreenshots.exe'
& $compiler /nologo /codepage:65001 /target:exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ('/out:'+$captureExe) (Join-Path $sourceRoot 'CaptureScreenshots.cs')
if($LASTEXITCODE -ne 0){throw 'Screenshot helper build failed'}
$captureRoot=Join-Path $output ('capture-'+[Guid]::NewGuid().ToString('N'))
$previousProfile=$env:FLOWLAUNCH_PROMPTS_DATA_DIR
try {
    $env:FLOWLAUNCH_PROMPTS_DATA_DIR=Join-Path $captureRoot 'profile'
    & $captureExe $exePath (Join-Path $captureRoot 'screenshots') (Join-Path $captureRoot 'fixture')
    if($LASTEXITCODE -ne 0){throw 'Packaged interface capture failed'}
} finally {$env:FLOWLAUNCH_PROMPTS_DATA_DIR=$previousProfile}
foreach ($name in $screenshots) { Copy-Item -LiteralPath (Join-Path $captureRoot ('screenshots/'+$name)) -Destination (Join-Path $packageRoot $name) -Force }
$hashLines = foreach ($name in $fileNames | Where-Object { $_ -ne 'SHA256SUMS.txt' }) { (Get-FileHash -LiteralPath (Join-Path $packageRoot $name) -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name }
[IO.File]::WriteAllLines((Join-Path $packageRoot 'SHA256SUMS.txt'),[string[]]$hashLines,(New-Object Text.UTF8Encoding $false))

# Explicit allowlist, never zip a working directory or user profile recursively.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $output 'FlowLaunch.zip'
$temporaryZip = Join-Path $output ('package-' + [Guid]::NewGuid().ToString('N') + '.zip')
try {
    $archive = [IO.Compression.ZipFile]::Open($temporaryZip,[IO.Compression.ZipArchiveMode]::Create)
    try { foreach ($name in $fileNames) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $packageRoot $name),('FlowLaunch/'+$name),[IO.Compression.CompressionLevel]::Optimal) | Out-Null } }
    finally { $archive.Dispose() }
    Move-Item -LiteralPath $temporaryZip -Destination $zipPath -Force
} finally { if (Test-Path -LiteralPath $temporaryZip) { Remove-Item -LiteralPath $temporaryZip } }
Write-Output $exePath
Write-Output $zipPath
