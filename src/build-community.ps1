param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$sourceRoot = $PSScriptRoot
$workspaceRoot = [IO.Path]::GetFullPath((Join-Path $sourceRoot '../..'))
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $sourceRoot '../dist' }
$packageRoot = Join-Path $output 'JANUS'
$communityRoot = Join-Path $sourceRoot 'community'
$screenshots = @('01-workflow-wheel.png','02-prompt-editor.png','03-template-manager.png')
$fileNames = @('JANUS.exe','workflows.json','janus.ps1','README.md','API.md','NOTICE.txt','CLIENTS.md','AGENT-ADAPTER-GUIDE.md','AI-ADAPTER-PROMPT.md','SHA256SUMS.txt') + $screenshots
New-Item -ItemType Directory -Path $output, $packageRoot -Force | Out-Null
$unexpected = @(Get-ChildItem -LiteralPath $packageRoot -Force | Where-Object { $_.PSIsContainer -or $_.Name -notin $fileNames })
if ($unexpected.Count -gt 0) { throw 'Unexpected files in the release directory. Use an empty output directory to avoid packaging personal data.' }

# Build the retained icon directly from its shared artwork; no full-edition build or service is required.
Add-Type -AssemblyName System.Drawing
$crest = Join-Path $sourceRoot 'assets/fusion-crest.png'
$iconPath = Join-Path $output 'janus-build.ico'
$image = [Drawing.Image]::FromFile($crest)
$bitmap = New-Object Drawing.Bitmap 256,256
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$png = New-Object IO.MemoryStream
try {
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.DrawImage($image,0,0,256,256)
    $bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $bytes = $png.ToArray()
    $stream = [IO.File]::Create($iconPath)
    $writer = New-Object IO.BinaryWriter $stream
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]1)
        $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$bytes.Length); $writer.Write([uint32]22); $writer.Write($bytes)
    } finally { $writer.Dispose(); $stream.Dispose() }
} finally { $png.Dispose(); $graphics.Dispose(); $bitmap.Dispose(); $image.Dispose() }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Build requires Windows x64 and .NET Framework 4.8.' }
$wpf = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/WPF'
$sources = @('CommunityProgram.cs','Program.cs','JanusProfile.cs','SphereGesture.cs','PromptWorkflows.cs','WorkflowStore.cs','WorkflowManager.cs','WorkflowApi.cs','TemplateVariables.cs','SharedVariables.cs','FillingPresets.cs','JanusTheme.cs','WorkflowWheel.cs','PromptComposer.cs','NativeAgentDelivery.cs','ClientDelivery.cs') | ForEach-Object { Join-Path $sourceRoot $_ }
$exePath = Join-Path $packageRoot 'JANUS.exe'
$arguments = @('/nologo','/codepage:65001','/target:winexe','/platform:x64','/optimize+','/define:JANUS_COMMUNITY','/main:BrainResearchDock.PromptToolProgram',('/win32icon:'+$iconPath),'/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll',"/r:$wpf/UIAutomationClient.dll","/r:$wpf/UIAutomationTypes.dll","/r:$wpf/WindowsBase.dll",('/resource:'+$crest+',FusionCrest.png'),('/out:'+$exePath))
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw 'JANUS build failed.' }
foreach ($name in @('workflows.json','janus.ps1','README.md','API.md')) {
    $source = Join-Path $communityRoot $name
    $target = Join-Path $packageRoot $name
    # Windows PowerShell 5.1 requires the BOM to parse UTF-8 scripts containing Chinese.
    if ($name -like '*.ps1') { [IO.File]::WriteAllText($target,[IO.File]::ReadAllText($source,[Text.Encoding]::UTF8),(New-Object Text.UTF8Encoding $true)) }
    else { Copy-Item -LiteralPath $source -Destination $target -Force }
}
foreach ($doc in @('CLIENTS.md','AGENT-ADAPTER-GUIDE.md','AI-ADAPTER-PROMPT.md')) { Copy-Item -LiteralPath (Join-Path $sourceRoot $doc) -Destination (Join-Path $packageRoot $doc) -Force }
$notice = (Get-Content -LiteralPath (Join-Path $sourceRoot 'PromptDock-NOTICE.txt') -Encoding UTF8 | Where-Object { $_ -notmatch '^Local reference:' }) -join "`r`n"
[IO.File]::WriteAllText((Join-Path $packageRoot 'NOTICE.txt'),$notice,(New-Object Text.UTF8Encoding $false))
foreach ($name in $screenshots) { Copy-Item -LiteralPath (Join-Path $communityRoot ('screenshots/'+$name)) -Destination (Join-Path $packageRoot $name) -Force }
$hashLines = foreach ($name in $fileNames | Where-Object { $_ -ne 'SHA256SUMS.txt' }) { (Get-FileHash -LiteralPath (Join-Path $packageRoot $name) -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name }
[IO.File]::WriteAllLines((Join-Path $packageRoot 'SHA256SUMS.txt'),[string[]]$hashLines,(New-Object Text.UTF8Encoding $false))

# Explicit allowlist, never zip a working directory or user profile recursively.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $output 'JANUS.zip'
$temporaryZip = Join-Path $output ('package-' + [Guid]::NewGuid().ToString('N') + '.zip')
try {
    $archive = [IO.Compression.ZipFile]::Open($temporaryZip,[IO.Compression.ZipArchiveMode]::Create)
    try { foreach ($name in $fileNames) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $packageRoot $name),('JANUS/'+$name),[IO.Compression.CompressionLevel]::Optimal) | Out-Null } }
    finally { $archive.Dispose() }
    Move-Item -LiteralPath $temporaryZip -Destination $zipPath -Force
} finally { if (Test-Path -LiteralPath $temporaryZip) { Remove-Item -LiteralPath $temporaryZip } }
Write-Output $exePath
Write-Output $zipPath
