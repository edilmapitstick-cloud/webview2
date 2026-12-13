[CmdletBinding()]
param(
 [string]$InstallDir=(Join-Path $env:LOCALAPPDATA 'Programs\CodexWebView2'),
 [switch]$NoShortcut,
 [switch]$SkipOCR,
 [switch]$BrowserOnly
)
$ErrorActionPreference='Stop'
if(-not [Environment]::Is64BitOperatingSystem -or $env:OS -ne 'Windows_NT'){throw '需要 Windows x64'}
$InstallDir=[IO.Path]::GetFullPath($InstallDir)
$zip=Join-Path $PSScriptRoot 'runtime.zip'
if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne '705CCA6159E2B186BE776AABE9C5387F0513421AF88D58FED045C8284E39C141'){throw '程序包校验失败，请重新下载完整仓库。'}
$marker=Join-Path $InstallDir 'installed.txt'
if((Test-Path -LiteralPath $InstallDir) -and (Get-ChildItem -LiteralPath $InstallDir -Force|Select-Object -First 1)){
 if(!(Test-Path -LiteralPath $marker) -or (Get-Content $marker -First 1) -ne 'CodexWebView2 v1'){throw '目标目录已有其他文件，请选空目录。'}
}
function Find-Python311 {
 $paths=@("$env:LOCALAPPDATA\Programs\Python\Python311\python.exe","$env:ProgramFiles\Python311\python.exe")
 foreach($key in 'HKCU:\Software\Python\PythonCore\3.11\InstallPath','HKLM:\Software\Python\PythonCore\3.11\InstallPath'){
  if(Test-Path $key){$paths+=(Get-Item $key).GetValue('ExecutablePath')}
 }
 $paths+=@(Get-Command python.exe -All -ErrorAction SilentlyContinue|ForEach-Object {$_.Source})
 foreach($p in $paths){
  if($p -and $p -notmatch '\\WindowsApps\\' -and (Test-Path -LiteralPath $p)){
   & $p -I -c "import sys;sys.exit(0 if sys.version_info[:2]==(3,11) and sys.maxsize>2**32 else 1)"
   if(!$LASTEXITCODE){return $p}
  }
 }
}
$engines=@("$([Environment]::GetFolderPath('ProgramFilesX86'))\Microsoft\EdgeWebView\Application","$env:LOCALAPPDATA\Microsoft\EdgeWebView\Application","$env:ProgramFiles\Microsoft\EdgeWebView\Application")
if(!($engines|Where-Object {Test-Path "$_\*\msedgewebview2.exe"})){
 & winget install --id Microsoft.EdgeWebView2Runtime --exact --source winget --silent
 if($LASTEXITCODE){throw '请检查 WebView2 Runtime 是否可用。'}
}
if(!$BrowserOnly){
 $py=Find-Python311
 if(!$py){
  & winget install --id Python.Python.3.11 --exact --scope user --architecture x64 --source winget --silent
  $py=Find-Python311
  if(!$py){throw '无法定位 Python 3.11 x64。'}
 }
}
$null=New-Item -ItemType Directory -Path $InstallDir -Force
Set-Content -LiteralPath $marker -Value 'CodexWebView2 v1' -Encoding ascii
$target=Join-Path $InstallDir 'app'
if(Get-Process -Name webview2,Session -ErrorAction SilentlyContinue|Where-Object {$_.Path -like "$target\*"}){throw '请先关闭此安装目录下运行中的浏览器和任务。'}
$null=New-Item -ItemType Directory -Path $target -Force
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'app') -Force|Copy-Item -Destination $target -Recurse -Force
Expand-Archive -LiteralPath $zip -DestinationPath $target -Force
$wv=Join-Path $target '工具\webview'
Get-ChildItem -LiteralPath $target -Filter '*.dll' -Force |Copy-Item -Destination $wv -Force
foreach($notice in 'LICENSE.txt','NOTICE.txt'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot ("third-party/WebView2/"+$notice)) -Destination $wv -Force}
$exe=Join-Path $target 'webview2.exe'
$check=Start-Process -FilePath $exe -ArgumentList '--selftest' -Wait -PassThru -WindowStyle Hidden
if($check.ExitCode -ne 0){throw "窗口自检失败 $($check.ExitCode)"}
if(!$BrowserOnly){
 $venv=Join-Path $InstallDir 'venv'
 $python=Join-Path $venv 'Scripts\python.exe'
 if(!(Test-Path -LiteralPath $python)){& $py -I -m venv $venv;if($LASTEXITCODE){throw '虚拟环境创建失败'}}
 if(!$SkipOCR){
  & $python -m pip install --disable-pip-version-check --only-binary=:all: --timeout 60 -r (Join-Path $PSScriptRoot 'requirements.txt')
  if($LASTEXITCODE){throw 'OCR 依赖安装失败。检查 PyPI 网络或使用 -SkipOCR。'}
 }
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'wv.cmd') -Destination $InstallDir -Force
 $testOut=Join-Path $env:TEMP ("wv-test-"+[guid]::NewGuid().ToString('N'))
 $testArgs=@('-X','utf8',(Join-Path $target 'webview2.py'),'test','--read','--out',$testOut)
 if(!$SkipOCR){$testArgs+='--ocr'}
 & $python @testArgs
 if($LASTEXITCODE){throw '后台页面自检失败。请检查 WebView2 Runtime 和 Python 依赖。'}
 $record=Get-Content -LiteralPath (Join-Path $testOut '02.json') -Raw -Encoding utf8|ConvertFrom-Json
 if(!$record.content.tables -or (!$SkipOCR -and !$record.ocr)){throw '测试页内容不完整。'}
 Write-Host "后台入口 $InstallDir\wv.cmd"
}
if(!$NoShortcut){
 $desktop=[Environment]::GetFolderPath('DesktopDirectory')
 $shell=New-Object -ComObject WScript.Shell
 $link=Join-Path $desktop 'webview2.lnk'
 if((Test-Path -LiteralPath $link) -and $shell.CreateShortcut($link).TargetPath -ne $exe){$link=Join-Path $desktop 'webview2 (Codex).lnk'}
 if((Test-Path -LiteralPath $link) -and $shell.CreateShortcut($link).TargetPath -ne $exe){throw '快捷方式已被其他程序使用，请用 -NoShortcut 安装。'}
 $shortcut=$shell.CreateShortcut($link)
 $shortcut.TargetPath=$exe
 $shortcut.WorkingDirectory=$target
 $shortcut.IconLocation="$target\工具\webview2-wave.ico,0"
 $shortcut.Save()
 if($shell.CreateShortcut($link).TargetPath -ne $exe){throw '快捷方式验证失败'}
 Write-Host "桌面快捷方式 $link"
}
Write-Host "安装完成 $exe"
