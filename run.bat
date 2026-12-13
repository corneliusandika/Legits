@echo off
setlocal
cd /d "%~dp0"

echo ============================================
echo  Legits - jalankan di lokal
echo ============================================

where dotnet >nul 2>&1
if errorlevel 1 (
    echo .NET SDK belum terpasang. Unduh .NET 10 SDK dari https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

echo [1/2] Memastikan SQL Server LocalDB berjalan...
sqllocaldb start MSSQLLocalDB >nul 2>&1

echo [2/2] Menjalankan aplikasi (database dibuat otomatis saat pertama kali)...
echo.
echo  URL   : http://localhost:5204
echo  Login : sari@legits.test / Legits123  (penjual)
echo          nadia@legits.test / Legits123 (pembeli)
echo.
start "" "http://localhost:5204"
dotnet run --project Legits\Legits.csproj --launch-profile http
