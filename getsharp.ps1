# Downloads SharpCompress and its dependencies from NuGet.
# Version: the newest 0.50.x from GitHub releases (1.0.0 does not support .NET Framework 4).
# The ready-made net48 DLL only exists in the NuGet package, so the package is fetched from there.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$base = 'https://api.nuget.org/v3-flatcontainer'
$gh = 'https://api.github.com/repos/adamhathcock/sharpcompress'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$lib = Join-Path $root 'lib'
if (-not (Test-Path $lib)) { New-Item -ItemType Directory $lib | Out-Null }

function LatestSharp {
    try {
        $h = @{ 'User-Agent' = 'Dosya Gezgini'; 'Accept' = 'application/vnd.github+json' }
        $r = (Invoke-WebRequest ($gh + '/releases?per_page=30') -Headers $h -UseBasicParsing).Content | ConvertFrom-Json
        $tags = @($r | ForEach-Object { $_.tag_name } | Where-Object { $_ -match '^0\.50\.' -and $_ -notmatch '-' })
        if ($tags.Count -gt 0) { return $tags[0] }
    } catch { }
    # Fallback: the highest 0.50.x in the NuGet version list
    $j = (Invoke-WebRequest ($base + '/sharpcompress/index.json') -UseBasicParsing).Content | ConvertFrom-Json
    $st = @($j.versions | Where-Object { $_ -match '^0\.50\.' -and $_ -notmatch '-' })
    return $st[-1]
}

$pkgs = @(
    @{ Id = 'SharpCompress'; Ver = 'LATEST'; Prefs = @('lib/net48/SharpCompress.dll', 'lib/netstandard2.0/SharpCompress.dll') },
    @{ Id = 'Microsoft.Bcl.AsyncInterfaces'; Ver = '8.0.0'; Prefs = @('lib/net462/Microsoft.Bcl.AsyncInterfaces.dll', 'lib/netstandard2.0/Microsoft.Bcl.AsyncInterfaces.dll') },
    @{ Id = 'System.Threading.Tasks.Extensions'; Ver = '4.5.4'; Prefs = @('lib/net461/System.Threading.Tasks.Extensions.dll', 'lib/netstandard2.0/System.Threading.Tasks.Extensions.dll') },
    @{ Id = 'System.Text.Encoding.CodePages'; Ver = '8.0.0'; Prefs = @('lib/net462/System.Text.Encoding.CodePages.dll', 'lib/netstandard2.0/System.Text.Encoding.CodePages.dll') },
    @{ Id = 'System.Memory'; Ver = '4.5.5'; Prefs = @('lib/net461/System.Memory.dll', 'lib/net462/System.Memory.dll', 'lib/netstandard2.0/System.Memory.dll') },
    @{ Id = 'System.Buffers'; Ver = '4.5.1'; Prefs = @('lib/netstandard2.0/System.Buffers.dll') },
    @{ Id = 'System.Runtime.CompilerServices.Unsafe'; Ver = '6.0.0'; Prefs = @('lib/net461/System.Runtime.CompilerServices.Unsafe.dll', 'lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll') },
    @{ Id = 'System.Numerics.Vectors'; Ver = '4.5.0'; Prefs = @('lib/net46/System.Numerics.Vectors.dll', 'lib/netstandard2.0/System.Numerics.Vectors.dll') }
)

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

foreach ($pk in $pkgs) {
    $ver = $pk.Ver
    if ($ver -eq 'LATEST') { $ver = LatestSharp }
    $id = $pk.Id.ToLowerInvariant()
    $vv = $ver.ToLowerInvariant()
    $url = $base + '/' + $id + '/' + $vv + '/' + $id + '.' + $vv + '.nupkg'
    $z = Join-Path $env:TEMP ('dg-' + $id + '-' + $vv + '.zip')
    Write-Host ('Downloading: ' + $pk.Id + ' ' + $ver + ' ...')
    Invoke-WebRequest $url -OutFile $z -UseBasicParsing
    $a = [IO.Compression.ZipFile]::OpenRead($z)
    try {
        $hit = $null
        foreach ($pref in $pk.Prefs) {
            $e = $a.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq $pref } | Select-Object -First 1
            if ($e) { $hit = $e; break }
        }
        if (-not $hit) {
            $want = '/' + $id + '.dll'
            $hit = $a.Entries | Where-Object {
                $n = $_.FullName.Replace('\', '/').ToLowerInvariant()
                $n.EndsWith($want) -and ($n.IndexOf('net4') -ge 0 -or $n.IndexOf('netstandard2.0') -ge 0)
            } | Select-Object -First 1
        }
        if (-not $hit) { throw ('No compatible DLL found in the ' + $pk.Id + ' package') }
        $dest = Join-Path $lib ($pk.Id + '.dll')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($hit, $dest, $true)
        Write-Host ('  -> ' + $dest + ' (' + $hit.FullName + ')')
    } finally {
        $a.Dispose()
        Remove-Item $z -ErrorAction SilentlyContinue
    }
}
Write-Host 'Done.'
