# AcePDF'i kurar: programı sabit klasörüne koyar ve Windows'a PDF açıcı olarak tanıtır.
# Yalnız bu kullanıcı için çalışır (HKCU); yönetici izni gerekmez.
# Geri almak için: kaldir.ps1
#
# Kullanım:  powershell -ExecutionPolicy Bypass -File kur.ps1

$ErrorActionPreference = 'Stop'
$depo   = $PSScriptRoot
$hedef  = Join-Path $env:LOCALAPPDATA 'Programs\AcePDF'
$exe    = Join-Path $hedef 'AcePDF.exe'
$simge  = Join-Path $hedef 'AcePDF.ico'
$progId = 'AcePDF.pdf'

# Kurulu program açıksa dosyalar kilitlidir; üzerine yazmadan dur.
$acik = Get-Process AcePDF -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($acik) {
    Write-Host "AcePDF şu an açık ($($acik.Count) pencere). Pencereleri kapatıp yeniden çalıştır." -ForegroundColor Yellow
    exit 1
}

Write-Host '1/3 Program derleniyor...'
$gecici = Join-Path $depo 'src\AcePdf\bin\kurulum'
if (Test-Path $gecici) { Remove-Item $gecici -Recurse -Force }
dotnet publish (Join-Path $depo 'src\AcePdf\AcePdf.csproj') -c Release -o $gecici --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host 'Derleme başarısız; kurulum yapılmadı.' -ForegroundColor Red; exit 1 }

Write-Host "2/3 Dosyalar kopyalanıyor: $hedef"
New-Item -ItemType Directory -Force $hedef | Out-Null
Get-ChildItem $gecici -File | Where-Object Extension -ne '.pdb' | Copy-Item -Destination $hedef -Force
Copy-Item (Join-Path $depo 'simge\AcePDF.ico') $simge -Force

Write-Host '3/3 Windows''a tanıtılıyor...'
function Anahtar($yol, $degerler) {
    New-Item -Path $yol -Force | Out-Null
    foreach ($ad in $degerler.Keys) {
        if ($ad -eq '') { Set-Item -Path $yol -Value $degerler[$ad] }
        else { New-ItemProperty -Path $yol -Name $ad -Value $degerler[$ad] -PropertyType String -Force | Out-Null }
    }
}
$siniflar = 'HKCU:\Software\Classes'
$komut = "`"$exe`" `"%1`""

# PDF dosya türü: adı, simgesi ve çift tıklanınca çalışacak komut.
Anahtar "$siniflar\$progId"                    @{ '' = 'PDF Belgesi'; 'FriendlyTypeName' = 'PDF Belgesi' }
Anahtar "$siniflar\$progId\DefaultIcon"        @{ '' = "`"$simge`"" }
Anahtar "$siniflar\$progId\shell\open\command" @{ '' = $komut }

# ".pdf şununla da açılabilir" listesi.
Anahtar "$siniflar\.pdf\OpenWithProgids"       @{ $progId = '' }

# "Birlikte aç" penceresinde görünen uygulama kaydı.
Anahtar "$siniflar\Applications\AcePDF.exe"                    @{ 'FriendlyAppName' = 'AcePDF' }
Anahtar "$siniflar\Applications\AcePDF.exe\DefaultIcon"        @{ '' = "`"$exe`",0" }
Anahtar "$siniflar\Applications\AcePDF.exe\shell\open\command" @{ '' = $komut }
Anahtar "$siniflar\Applications\AcePDF.exe\SupportedTypes"     @{ '.pdf' = '' }

# Ayarlar > Varsayılan uygulamalar listesinde görünmesi için.
Anahtar 'HKCU:\Software\AcePDF\Capabilities' @{
    'ApplicationName'        = 'AcePDF'
    'ApplicationDescription' = 'Sade PDF görüntüleyici'
    'ApplicationIcon'        = "`"$exe`",0"
}
Anahtar 'HKCU:\Software\AcePDF\Capabilities\FileAssociations' @{ '.pdf' = $progId }
Anahtar 'HKCU:\Software\RegisteredApplications'               @{ 'AcePDF' = 'Software\AcePDF\Capabilities' }

# Başlat menüsü kısayolu.
$kisayol = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\AcePDF.lnk'
$k = (New-Object -ComObject WScript.Shell).CreateShortcut($kisayol)
$k.TargetPath = $exe; $k.WorkingDirectory = $hedef; $k.IconLocation = "$exe,0"; $k.Description = 'Sade PDF görüntüleyici'
$k.Save()

# Dosya Gezgini'ne "dosya türleri değişti" de ki simgeler yenilensin.
Add-Type -Namespace AcePdfKur -Name Kabuk -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int olay, uint bayrak, System.IntPtr a, System.IntPtr b);'
[AcePdfKur.Kabuk]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

Write-Host ''
Write-Host "Kuruldu: $exe" -ForegroundColor Green
Write-Host 'Son adım sende: bir PDF''e sağ tıkla > Birlikte aç > Başka bir uygulama seç > AcePDF > Her zaman.'
