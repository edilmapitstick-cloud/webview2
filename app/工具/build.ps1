$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$flags=@('/nologo','/target:winexe','/platform:x64','/optimize+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:webview\Microsoft.Web.WebView2.Core.dll','/resource:home.html,Homepage','/win32icon:webview2-wave.ico')
& $csc @flags /out:..\webview2.exe /r:webview\Microsoft.Web.WebView2.WinForms.dll Reader.cs BrowserPane.cs Home.cs
if($LASTEXITCODE){throw 'browser build failed'}
& $csc @flags /out:webview\Session.exe /resource:fixture.html,Demo /resource:page-actions.js,Actions Session.cs Home.cs
if($LASTEXITCODE){throw 'session build failed'}
