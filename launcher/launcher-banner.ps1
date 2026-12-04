# The launcher's name: V and I in the logo's pink (#E73AC2), "ons" in the
# console's own colour. Falls back to plain text on a console without colour.
$pink = "231;58;194"

Add-Type -Namespace VonsI -Name Console -MemberDefinition @'
[DllImport("kernel32.dll", SetLastError = true)]
public static extern IntPtr GetStdHandle(int n);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern bool GetConsoleMode(IntPtr h, out uint mode);
[DllImport("kernel32.dll", SetLastError = true)]
public static extern bool SetConsoleMode(IntPtr h, uint mode);
'@

$h = [VonsI.Console]::GetStdHandle(-11)
[uint32]$mode = 0
$vt = [VonsI.Console]::GetConsoleMode($h, [ref]$mode)
if ($vt) { $vt = [VonsI.Console]::SetConsoleMode($h, ($mode -bor 0x0004)) }

if ($vt) {
    $esc = [string][char]27
    $bold = $esc + "[1m"
    $pinkOn = $esc + "[38;2;" + $pink + "m"
    $off = $esc + "[0m"
    Write-Host ("   " + $pinkOn + "V" + $off + $bold + "ons" + $off + $pinkOn + "I" + $off)
    Write-Host ""
} else {
    Write-Host "   VonsI"
    Write-Host ""
}
