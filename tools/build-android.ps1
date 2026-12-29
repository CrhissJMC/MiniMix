# Compila la app de Android firmada y la deja en src\MiniMixer\Remote\MiniMixer.apk, desde donde el PC la incluye
# para instalarla con un QR (compilar después Mini-Mixer con install.ps1 o build-release.ps1).
#
# Necesita JDK 17, Android SDK y Gradle 8.9 en D:\Android (o en -Tools): jdk\, sdk\ y gradle\.
# La clave de firma se crea la primera vez en %USERPROFILE%\.minimixer. GUÁRDALA: sin ella no se pueden publicar
# actualizaciones que se instalen encima de las anteriores.
#
# Uso: powershell -ExecutionPolicy Bypass -File tools\build-android.ps1
param([string]$Tools = 'D:\Android')
$ErrorActionPreference = 'Stop'

$env:JAVA_HOME = Join-Path $Tools 'jdk'
$env:ANDROID_HOME = Join-Path $Tools 'sdk'
$env:ANDROID_USER_HOME = Join-Path $Tools 'home'
$env:GRADLE_USER_HOME = Join-Path $Tools 'gradle-home'
$project = Join-Path $PSScriptRoot '..\android'

$keys = Join-Path $env:USERPROFILE '.minimixer'
$properties = Join-Path $keys 'signing.properties'
if (-not (Test-Path $properties)) {
    New-Item -ItemType Directory -Force $keys | Out-Null
    $store = Join-Path $keys 'minimixer.jks'
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $env:MM_PASS = -join ($bytes | ForEach-Object { $_.ToString('x2') })
    & "$env:JAVA_HOME\bin\keytool.exe" -genkeypair -keystore $store -alias minimixer -keyalg RSA -keysize 3072 -validity 12000 `
        -dname 'CN=Mini-Mixer' -storepass:env MM_PASS -keypass:env MM_PASS
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear la clave de firma' }
    [IO.File]::WriteAllLines($properties, @("storeFile=$($store.Replace('\', '/'))", "password=$env:MM_PASS"))
    $env:MM_PASS = $null
    Write-Host "Clave de firma creada en $keys. Haz una copia de esa carpeta."
}

& (Join-Path $Tools 'gradle\bin\gradle.bat') -p $project assembleRelease --console=plain -q
if ($LASTEXITCODE -ne 0) { throw 'La compilación de Android falló' }
$apk = Join-Path $project 'app\build\outputs\apk\release\app-release.apk'
Copy-Item $apk (Join-Path $PSScriptRoot '..\src\MiniMixer\Remote\MiniMixer.apk') -Force
Write-Host ("Listo: {0:0.0} MB" -f ((Get-Item $apk).Length / 1MB))
