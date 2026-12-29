$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$framework = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler = Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$compiler) {throw 'Install .NET SDK first'}
$refs = @('mscorlib','System','System.Core','System.Xml','System.Xaml','System.Web.Extensions','WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','WPF\UIAutomationClient','WPF\UIAutomationTypes') | ForEach-Object { "/reference:$framework\$_.dll" }
$extra=@()
if(Test-Path PartyLink.ico){$extra+='/win32icon:PartyLink.ico'}
dotnet $compiler.FullName /nologo /target:winexe /nostdlib /noconfig /optimize+ /deterministic+ /platform:x64 /out:PartyLink.exe /resource:Main.xaml,Main.xaml @extra @refs /resource:PartyCore.dll,PartyCore.dll App.cs Core.cs Journal.cs Social.cs Tests.cs
if ($LASTEXITCODE) {throw 'Build failed'}


