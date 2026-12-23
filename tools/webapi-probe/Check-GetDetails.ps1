<#
.SYNOPSIS
    Shows what Steam's Web API method IPublishedFileService/GetDetails returns
    with your own Web API key - required items, gallery, anything about DLC -
    for a few Workshop mods whose pages are known.

.DESCRIPTION
    A probe for the roadmap point "optional Steam Web API key" (docs/TODO.md).
    It makes three requests to api.steampowered.com and nothing else:

      1. ISteamWebAPIUtil/GetSupportedAPIList - Steam's own list of methods,
         which with a key includes the parameters of GetDetails and QueryFiles
         (GetDetails is not described in the published documentation).
      2. IPublishedFileService/GetDetails for the mods below, asking for
         children (required items), additional previews (gallery) and all
         other optional parts.
      3. A dependency method, if step 1 lists one.

    The key is sent only in the "x-webapi-key" header, never in an address,
    and is neither printed nor written to a file. The answers are saved in
    the "output" folder beside this script; they contain no key and can be
    attached to an issue as they are.

    Your key is personal: Steam's terms say to keep it confidential. Create
    one at https://steamcommunity.com/dev/apikey.

.PARAMETER Ids
    Workshop ids to look up. Defaults to mods whose pages were checked by hand.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Check-GetDetails.ps1
    Asks for the key without showing it.

.EXAMPLE
    $env:STEAM_WEBAPI_KEY = '...'; .\Check-GetDetails.ps1
#>
param(
    [string[]]$Ids = @(
        '2023507013',   # Vanilla Expanded Framework (RimWorld): requires Harmony 2009463077
        '884461846',    # Solar's GDCW P226 (Garry's Mod): 4 gallery images, no requirement
        '2566953935',   # '86 Oshkosh P19A (Project Zomboid): requires that DAMN Library 3171167894
        '3256974620'    # Milira Race (RimWorld): requires 839005762 and 2988801276, and the DLCs Royalty and Biotech
    ),
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 does not use TLS 1.2 by default everywhere
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot 'output' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# --- The key: from the environment, or asked for without echo -------------
$key = $env:STEAM_WEBAPI_KEY
if (-not $key) {
    $secure = Read-Host 'Steam Web API key (not shown while typing)' -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { $key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}
if (-not $key -or -not $key.Trim()) { Write-Host 'No key given - nothing to do.'; exit 1 }
$headers = @{ 'x-webapi-key' = $key.Trim() }
$key = $null

# One request; returns the parsed answer, or $null with the status printed.
# The address carries no key, so error messages are safe to show.
function Invoke-SteamApi([string]$Path, [string]$Query, [string]$SaveAs) {
    $uri = "https://api.steampowered.com/$Path/"
    if ($Query) { $uri += "?$Query" }
    try {
        $response = Invoke-WebRequest -Uri $uri -Headers $headers -Method Get -TimeoutSec 30 -UseBasicParsing
    }
    catch {
        $status = ''
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        Write-Host "  $Path answered $status - $($_.Exception.Message)" -ForegroundColor Yellow
        return $null
    }
    if ($SaveAs) { [IO.File]::WriteAllText((Join-Path $OutDir $SaveAs), $response.Content) }
    return ($response.Content | ConvertFrom-Json)
}

function Show-Method($Method) {
    Write-Host ("  {0} v{1} ({2})" -f $Method.name, $Method.version, $Method.httpmethod)
    foreach ($p in $Method.parameters) {
        $optional = if ($p.optional) { 'optional' } else { 'required' }
        Write-Host ("    {0,-32} {1,-10} {2,-9} {3}" -f $p.name, $p.type, $optional, $p.description)
    }
}

$failures = 0
function Check([bool]$Ok, [string]$What) {
    if ($Ok) { Write-Host "  ok    $What" -ForegroundColor Green }
    else { Write-Host "  FAIL  $What" -ForegroundColor Red; $script:failures++ }
}

# --- 1. Steam's own list of methods -----------------------------------------
Write-Host ''
Write-Host '1. Methods of IPublishedFileService available with this key' -ForegroundColor Cyan
$list = Invoke-SteamApi 'ISteamWebAPIUtil/GetSupportedAPIList/v1' '' $null
$dependencyMethod = $null
if ($list) {
    $service = $list.apilist.interfaces | Where-Object { $_.name -eq 'IPublishedFileService' }
    if ($service) {
        $service | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $OutDir 'IPublishedFileService-methods.json')
        Write-Host ('  ' + (($service.methods | ForEach-Object { $_.name }) -join ', '))
        foreach ($name in @('GetDetails', 'QueryFiles')) {
            $method = $service.methods | Where-Object { $_.name -eq $name } | Select-Object -First 1
            if ($method) { Show-Method $method } else { Write-Host "  $name is not in the list" -ForegroundColor Yellow }
        }
        $dependencyMethod = $service.methods | Where-Object { $_.name -like '*Depend*' } | Select-Object -First 1
        if (-not ($service.methods | Where-Object { $_.name -eq 'GetDetails' })) {
            Write-Host '  The list shows only the methods that need no key: Steam did not accept this key.' -ForegroundColor Yellow
            Write-Host '  Check it at https://steamcommunity.com/dev/apikey and run again.' -ForegroundColor Yellow
        }
    }
    else { Write-Host '  IPublishedFileService is not in the list' -ForegroundColor Yellow }
}

# --- 2. GetDetails with every optional part ----------------------------------
Write-Host ''
Write-Host '2. GetDetails for the test mods' -ForegroundColor Cyan
$query = @()
for ($i = 0; $i -lt $Ids.Count; $i++) { $query += "publishedfileids%5B$i%5D=$($Ids[$i])" }
$query += 'includetags=true', 'includeadditionalpreviews=true', 'includechildren=true',
          'includekvtags=true', 'includevotes=true', 'includemetadata=true',
          'includereactions=true', 'short_description=false', 'strip_description_bbcode=false',
          'return_playtime_stats=0', 'language=0'
$details = Invoke-SteamApi 'IPublishedFileService/GetDetails/v1' ($query -join '&') 'GetDetails.json'

if ($details) {
    foreach ($item in $details.response.publishedfiledetails) {
        Write-Host ''
        Write-Host ("  {0}  {1}  (app {2}, result {3})" -f $item.publishedfileid, $item.title, $item.consumer_appid, $item.result) -ForegroundColor White

        $children = @($item.children)
        Write-Host ("    children ({0}): {1}" -f $item.num_children, (($children | ForEach-Object { "$($_.publishedfileid) [type $($_.file_type)]" }) -join ', '))

        $previews = @($item.previews)
        Write-Host ("    previews: {0}" -f $previews.Count)
        foreach ($preview in $previews) {
            $where = if ($preview.url) { $preview.url } elseif ($preview.youtubevideoid) { "youtube $($preview.youtubevideoid)" } else { '' }
            Write-Host ("      type {0}  {1}  {2}" -f $preview.preview_type, $preview.filename, $where)
        }

        # Every field name, so nothing new goes unnoticed - DLC above all
        $fields = $item.PSObject.Properties.Name
        Write-Host ('    fields: ' + ($fields -join ', '))
        $dlcLike = $fields | Where-Object { $_ -match 'depend|dlc|required|app_' }
        if ($dlcLike) { Write-Host ('    possibly about DLC: ' + ($dlcLike -join ', ')) -ForegroundColor Yellow }
    }

    # What the Workshop pages show for these mods
    Write-Host ''
    Write-Host '   Compared with the Workshop pages:' -ForegroundColor Cyan
    $byId = @{}
    foreach ($item in $details.response.publishedfiledetails) { $byId[[string]$item.publishedfileid] = $item }
    if ($byId['2023507013']) { Check (@($byId['2023507013'].children | Where-Object { $_.publishedfileid -eq '2009463077' }).Count -eq 1) 'VEF lists Harmony (2009463077) as a child' }
    if ($byId['884461846'])  { Check (@($byId['884461846'].previews | Where-Object { $_.preview_type -eq 0 }).Count -ge 4) 'P226 has its 4 gallery images as image previews' }
    if ($byId['2566953935']) { Check (@($byId['2566953935'].children | Where-Object { $_.publishedfileid -eq '3171167894' }).Count -eq 1) 'Oshkosh lists that DAMN Library (3171167894) as a child' }
    if ($byId['3256974620']) { Check (@($byId['3256974620'].children | Where-Object { $_.publishedfileid -in @('839005762', '2988801276') }).Count -eq 2) 'Milira Race lists Humanoid Alien Races and Ancot Library as children' }
}

# --- 3. A dependency method, if Steam offers one -------------------------------
Write-Host ''
Write-Host '3. Required DLC' -ForegroundColor Cyan
if ($dependencyMethod) {
    Show-Method $dependencyMethod
    $answer = Invoke-SteamApi "IPublishedFileService/$($dependencyMethod.name)/v$($dependencyMethod.version)" 'publishedfileid=3256974620' "$($dependencyMethod.name).json"
    if ($answer) { Write-Host ('  ' + ($answer | ConvertTo-Json -Depth 6 -Compress)) }
}
else {
    Write-Host '  No dependency method listed for this key. Milira Race also needs Royalty and Biotech;'
    Write-Host '  see above whether GetDetails shows them in any field.'
}

Write-Host ''
Write-Host "Answers saved in $OutDir (no key in them)."
if ($failures -gt 0) { Write-Host "$failures check(s) did not match the Workshop pages." -ForegroundColor Red }
