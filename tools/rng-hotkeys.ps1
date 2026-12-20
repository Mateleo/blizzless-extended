# Diablo III RNG Debug Drop Hotkeys (Numpad 0-6)
# Sends GM chat commands directly when Diablo III is the active window.

Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class HotkeyNative {
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
}
"@
Add-Type -AssemblyName System.Windows.Forms

$bindings = [ordered]@{
    0x61 = '!drop leg'      # Numpad 1: Random Legendary/Set
    0x62 = '!drop ancient'  # Numpad 2: Guaranteed Ancient
    0x63 = '!drop primal'   # Numpad 3: Guaranteed Primal Ancient
    0x64 = '!drop rare'     # Numpad 4: Random Rare
    0x65 = '!drop magic'    # Numpad 5: Random Magic
    0x66 = '!drop gold'     # Numpad 6: Gold pile
    0x67 = '!drop shard'    # Numpad 7: Random Soul Shard
    0x68 = '!drop crucible' # Numpad 8: Angelic Crucible
    0x69 = '!drop ethereal' # Numpad 9: Random Ethereal weapon
    0x60 = '!materials'     # Numpad 0: All crafting materials
}

$prev = @{}
foreach ($vk in $bindings.Keys) { $prev[$vk] = $false }

Write-Host "Diablo III RNG Debug Hotkeys aktif (pencereyi kapatmak icin Ctrl+C):" -ForegroundColor Green
Write-Host "  Num 1 -> !drop leg      (Rastgele Legendary/Set)"
Write-Host "  Num 2 -> !drop ancient  (Garantili Ancient)"
Write-Host "  Num 3 -> !drop primal   (Garantili Primal Ancient)"
Write-Host "  Num 4 -> !drop rare     (Rastgele Rare)"
Write-Host "  Num 5 -> !drop magic    (Rastgele Magic)"
Write-Host "  Num 6 -> !drop gold     (Altin)"
Write-Host "  Num 7 -> !drop shard    (Rastgele Soul Shard)"
Write-Host "  Num 8 -> !drop crucible (Angelic Crucible)"
Write-Host "  Num 9 -> !drop ethereal (Rastgele Ethereal silah)"
Write-Host "  Num 0 -> !materials     (Malzemeler)"
Write-Host ""

$sb = New-Object System.Text.StringBuilder 256
while ($true) {
    $hwnd = [HotkeyNative]::GetForegroundWindow()
    $sb.Clear() | Out-Null
    [HotkeyNative]::GetWindowText($hwnd, $sb, $sb.Capacity) | Out-Null
    $title = $sb.ToString()

    foreach ($vk in $bindings.Keys) {
        $down = ([HotkeyNative]::GetAsyncKeyState($vk) -band 0x8000) -ne 0
        if ($down -and -not $prev[$vk] -and $title -like '*Diablo III*') {
            $cmd = $bindings[$vk]
            Write-Host "[$(Get-Date -Format 'HH:mm:ss')] $cmd" -ForegroundColor Cyan
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
            Start-Sleep -Milliseconds 60
            [System.Windows.Forms.SendKeys]::SendWait($cmd)
            Start-Sleep -Milliseconds 40
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
        }
        $prev[$vk] = $down
    }
    Start-Sleep -Milliseconds 35
}
