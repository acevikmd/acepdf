# AcePDF'i kaldırır: kur.ps1'in yaptığı her şeyi geri alır ("hiç kurulmamış gibi").
# Depodaki kaynak koda dokunmaz.
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File kaldir.ps1
#            ... -AyarlariTut   (pencere boyutu ayarını silmez)

param([switch]$AyarlariTut)

$ErrorActionPreference = 'Stop'
$hedef  = Join-Path $env:LOCALAPPDATA 'Programs\AcePDF'
$exe    = Join-Path $hedef 'AcePDF.exe'
$progId = 'AcePDF.pdf'

$acik = Get-Process AcePDF -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($acik) {
    Write-Host "AcePDF şu an açık ($($acik.Count) pencere). Pencereleri kapatıp yeniden çalıştır." -ForegroundColor Yellow
    exit 1
}

function Sil($yol) { if (Test-Path -LiteralPath $yol) { Remove-Item -LiteralPath $yol -Recurse -Force } }
function DegerSil($yol, $ad) {
    if ((Test-Path $yol) -and ($null -ne (Get-ItemProperty $yol -Name $ad -ErrorAction SilentlyContinue))) {
        Remove-ItemProperty -Path $yol -Name $ad -Force
    }
}

$siniflar = 'HKCU:\Software\Classes'
Sil "$siniflar\$progId"
Sil "$siniflar\Applications\AcePDF.exe"
Sil 'HKCU:\Software\AcePDF'
DegerSil "$siniflar\.pdf\OpenWithProgids" $progId
DegerSil 'HKCU:\Software\RegisteredApplications' 'AcePDF'

# Ali "her zaman AcePDF ile aç" seçtiyse Windows bunu burada tutar. Seçim AcePDF'i
# gösteriyorsa sil; Windows bir sonraki açılışta hangi programla açılacağını sorar.
$secim = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\UserChoice'
if ((Test-Path $secim) -and ((Get-ItemProperty $secim -ErrorAction SilentlyContinue).ProgId -eq $progId)) {
    try {
        # Windows bu anahtarı kilitli tuttuğu için PowerShell yerine doğrudan API ile silinir.
        $ust = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf', $true)
        $ust.DeleteSubKey('UserChoice', $false); $ust.Close()
    } catch {
        Write-Host 'Not: "her zaman AcePDF ile aç" seçimi silinemedi. Bir PDF''e sağ tıkla > Birlikte aç ile başka program seçebilirsin.' -ForegroundColor Yellow
    }
}
DegerSil 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\OpenWithProgids' $progId

Sil (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\AcePDF.lnk')
Sil $hedef
if (-not $AyarlariTut) { Sil (Join-Path $env:LOCALAPPDATA 'AcePDF') }

Add-Type -Namespace AcePdfKaldir -Name Kabuk -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int olay, uint bayrak, System.IntPtr a, System.IntPtr b);'
[AcePdfKaldir.Kabuk]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

Write-Host 'AcePDF kaldırıldı.' -ForegroundColor Green
