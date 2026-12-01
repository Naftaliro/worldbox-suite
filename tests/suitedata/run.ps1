# Offline check of the suite mods' player-data migration (Code/SuiteData.cs, the same in every mod):
# compiles EraChronicle's copy with a tiny UnityEngine stub using the Roslyn NeoModLoader ships, and
# runs the scenarios in MigrationDriver.cs against a temp folder. Needs WorldBox + NML installed.
#   powershell -ExecutionPolicy Bypass -File tests\suitedata\run.ps1 -Repo . -Tmp <empty temp folder>
param([string]$Repo, [string]$Tmp)
$ErrorActionPreference = 'Stop'
$G = 'C:\Program Files (x86)\Steam\steamapps\common\worldbox'
$A = "$G\worldbox_Data\StreamingAssets\mods\NML\Assemblies"
$global:RoslynDlls = @{}
Get-ChildItem $A -Filter *.dll | ForEach-Object { $global:RoslynDlls[$_.BaseName] = $_.FullName }
[AppDomain]::CurrentDomain.add_AssemblyResolve({
  param($s, $e)
  $n = $e.Name.Split(',')[0]
  $p = $global:RoslynDlls[$n]
  if ($p) { return [Reflection.Assembly]::LoadFrom($p) }
  return $null
})
foreach ($n in 'System.Runtime.CompilerServices.Unsafe','System.Buffers','System.Numerics.Vectors','System.Memory','System.Collections.Immutable','System.Reflection.Metadata','System.Text.Encoding.CodePages','System.Threading.Tasks.Extensions','Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { [void][System.Reflection.Assembly]::LoadFrom("$A\$n.dll") }
$refs = New-Object 'System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]'
foreach ($t in [object], [System.Uri], [System.Linq.Enumerable]) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($t.Assembly.Location)) }
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Latest)
$trees = New-Object 'System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]'
foreach ($f in "$Repo\mods\EraChronicle\Code\SuiteData.cs", "$Repo\local\MigrationDriver.cs") {
  $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([System.IO.File]::ReadAllText($f), $opts, $f, [System.Text.Encoding]::UTF8, [System.Threading.CancellationToken]::None))
}
$copts = New-Object Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('migtest', $trees, $refs, $copts)
$ms = New-Object System.IO.MemoryStream
$res = $comp.Emit($ms)
if (-not $res.Success) { $res.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }; exit 1 }
$asm = [Reflection.Assembly]::Load($ms.ToArray())
$asm.GetType('MigrationDriver').GetMethod('Run').Invoke($null, @($Tmp))
