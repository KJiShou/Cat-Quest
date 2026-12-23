# Exercise the real x64 player, layered pet, tray callbacks and original Unity companion.
# Only message windows belonging to this isolated development player. Do not move the mouse.
[CmdletBinding()]
param(
    [string]$Executable = 'Builds/WindowsPet/PetQA/CatQuest.exe',
    [switch]$ExpectMissingPlugin
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = (Resolve-Path -LiteralPath (Join-Path $root $Executable)).Path
$build = Split-Path -Parent $exe
$identity = Get-Content -Raw -LiteralPath (Join-Path $build 'catquest-build.json') | ConvertFrom-Json
if (!$identity.development -or $identity.productName -notmatch '^CatQuest SQLite Verification( |$)') {
    throw 'Use AppUpdateReleaseBuild.BuildWindowsVerificationBatch to create a separate test player.'
}
if ($ExpectMissingPlugin -and (Test-Path -LiteralPath (Join-Path $build 'CatQuest_Data/Plugins/x86_64/CatQuestWindowsPet.dll'))) {
    throw 'For this scenario, use a separate copy of the verification build without the native pet plug-in.'
}
if (Get-Process CatQuest -ErrorAction SilentlyContinue | Where-Object Path -eq $exe) {
    throw 'This verification player is already running.'
}
$folder = Join-Path $root ('Library/WindowsPet/smoke-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder) | Out-Null
$utf8 = [Text.UTF8Encoding]::new($false)
$log = Join-Path $folder 'Player.log'
Write-Output "Testing in $folder"
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class PetProbe {
    public struct Rect {
        public int left,top,right,bottom;
        public int Width { get { return right-left; } }
        public int Height { get { return bottom-top; } }
    }
    struct Point { public int x,y; }
    delegate bool Callback(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool PostMessage(IntPtr h, uint code, IntPtr wp, IntPtr lp);
    public static uint Owner;
    static bool Owned(IntPtr h) {
        uint pid;
        return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out pid)!=0 && pid==Owner;
    }
    public static IntPtr Find(string kind) {
        IntPtr match=IntPtr.Zero;
        EnumWindows((h,p)=>{
            if(!Owned(h))return true;
            var value=new StringBuilder(128);
            GetClassName(h,value,value.Capacity);
            if(value.ToString()!=kind)return true;
            match=h;
            return false;
        },IntPtr.Zero);
        return match;
    }
    public static Rect Bounds(IntPtr h) {
        Rect r;
        if(!Owned(h) || !GetWindowRect(h,out r))throw new Exception("Missing player window");
        return r;
    }
    public static string Probe(IntPtr h) {
        var r=Bounds(h);
        int inside=0,none=0,other=0;
        for(int y=10;y<r.Height;y+=15)for(int x=10;x<r.Width;x+=15){
            var w=WindowFromPoint(new Point{x=x+r.left,y=y+r.top});
            if(w==h)inside++;
            else if(w==IntPtr.Zero) none++;
            else other++;
        }
        return string.Format("({0},{1}) {2}x{3}, {4} opaque samples, {5} desktop, {6} no target",r.left,r.top,r.Width,r.Height,inside,other,none);
    }
    public static bool Hit(IntPtr h,int x,int y) {
        var r=Bounds(h);
        return WindowFromPoint(new Point{x=x+r.left,y=y+r.top})==h;
    }
    public static void Post(IntPtr h,uint message,int low,int high) {
        int packed=(low&65535)|(high<<16);
        if(!Owned(h)||!PostMessage(h,message,IntPtr.Zero,new IntPtr(packed)))
            throw new Exception("Could not message the verification player");
    }
    public static void Click(IntPtr h,int x,int y) {
        Post(h,0x201,x,y);
        Post(h,0x202,x,y);
    }
}
'@

function Write-PetJson($name,$value) {
    $path = Join-Path $folder $name
    [IO.File]::WriteAllText($path+'.pending',($value | ConvertTo-Json -Depth 8 -Compress),$utf8)
    [IO.File]::Move($path+'.pending',$path)
}
function Read-PetJson($name) {
    $path = Join-Path $folder $name
    if (Test-Path -LiteralPath $path) {
        try { return [IO.File]::ReadAllText($path) | ConvertFrom-Json }
        catch [IO.IOException] { return $null }
    }
}
function Wait-PetState([string]$label,[scriptblock]$condition,[int]$timeout=18) {
    $limit = [DateTime]::UtcNow.AddSeconds($timeout)
    Write-Verbose "Waiting for $label"
    do {
        if ($player.HasExited) { throw "Player exited during $label. See $log" }
        if (Test-Path -LiteralPath (Join-Path $folder 'smoke-error.txt')) { throw (Get-Content (Join-Path $folder 'smoke-error.txt') -Raw) }
        $state = Read-PetJson 'smoke-result.json'
        if ($state -and (& $condition)) { return $state }
        Start-Sleep -Milliseconds 80
    } while ([DateTime]::UtcNow -lt $limit)
    if ($menu -and [PetProbe]::IsWindowVisible($menu)) { Write-Host ([PetProbe]::Probe($menu)) }
    throw "Timed out during $label. $($state.phase) $($state.error) $($state.notificationError) See $log"
}
function Invoke-PetCommand([string]$action,[hashtable]$options=@{}) {
    $id = [Guid]::NewGuid().ToString('N')
    Write-PetJson 'smoke-command.json' (@{action=$action; requestId=$id} + $options)
    Wait-PetState $action { $state.requestId -eq $id } | Out-Null
}
function Open-PetMenu {
    $rect = [PetProbe]::Bounds($pet)
    [PetProbe]::Post($pet,0x205,[int]($rect.Width*.50),[int]($rect.Height*.80))
    Wait-PetState 'action menu' { [PetProbe]::IsWindowVisible($menu) -and [PetProbe]::Bounds($menu).Height -gt [PetProbe]::Bounds($menu).Width } | Out-Null
}
function Select-PetButton([int]$x,[int]$y) {
    $ratio = [PetProbe]::Bounds($menu).Width / 214.0
    [PetProbe]::Click($menu,[int]($x*$ratio),[int]($y*$ratio))
    Start-Sleep -Milliseconds 180
}

$player = $null
$context = [PetProbe]::SetThreadDpiAwarenessContext([IntPtr](-4))
try {
    Write-PetJson 'test-save.json' @{version=5;username='Pet verification';experience=10000;
        tutorial=@{version=1;dismissed=$true;taskStep=4};
        settings=@{notificationsEnabled=$false;soundVolume=0;musicVolume=0}}
    $run = [Guid]::NewGuid().ToString('N')
    $argsList = '--focus-smoke --desktop-pet --smoke-resident '+$run+' --smoke-dir "'+$folder+'" -force-d3d11 -logFile "'+$log+'" -screen-fullscreen 0 -screen-width 1280 -screen-height 720'
    $player = Start-Process -FilePath $exe -WorkingDirectory $build -ArgumentList $argsList -WindowStyle Hidden -PassThru
    [PetProbe]::Owner = $player.Id
    Wait-PetState 'startup' { $state.desktopMode -and !$state.widgetOpen } 70 | Out-Null
    Invoke-PetCommand 'pet-mode' @{enabled=$false}
    Wait-PetState 'switch while closed' { !$state.desktopMode -and !$state.widgetOpen } | Out-Null
    Invoke-PetCommand 'pet-mode' @{enabled=$true}
    Wait-PetState 'return while closed' { $state.desktopMode -and !$state.widgetOpen } | Out-Null
    Invoke-PetCommand 'notifications' @{enabled=$false}
    Invoke-PetCommand 'widget'
    if ($ExpectMissingPlugin) {
        Wait-PetState 'missing plug-in falls back to trainer' {
            if ($state.desktopMode -or !$state.widgetOpen -or $state.error -notlike '*Using the training window*') { return $false }
            try { $view = [IO.File]::ReadAllText((Join-Path $state.companionDirectory 'companion-window.json')) | ConvertFrom-Json }
            catch [IO.IOException] { return $false }
            $view.connected -and $view.nativeVisible -and $view.noPlayerStore -and
                [PetProbe]::Find('CatQuest.FloatingPet') -eq [IntPtr]::Zero
        } 60 | Out-Null
        $main = [PetProbe]::Find('UnityWndClass')
        [PetProbe]::Post($main,0x10,0,0)
        if (!$player.WaitForExit(20000) -or $player.ExitCode -ne 0) { throw 'Training window mode should exit normally.' }
        Write-Output 'PASS unavailable plug-in falls back to training, reports the issue and exits normally'
        return
    }
    Wait-PetState 'floating mode with reminders off' { $state.floatingPetOpen -and $state.notificationsRegistered -and !$state.notificationsEnabled } | Out-Null
    $main = [PetProbe]::Find('UnityWndClass')
    $tray = [PetProbe]::Find("CatQuest.FocusNotifications.$($player.Id)")
    $pet = [PetProbe]::Find('CatQuest.FloatingPet')
    $menu = [PetProbe]::Find('CatQuest.PetControls')
    Wait-PetState 'layered window' { [PetProbe]::IsWindowVisible($pet) } | Out-Null
    $bounds = [PetProbe]::Bounds($pet)
    $headX = [int]($bounds.Width * .60)
    $headY = [int]($bounds.Height * .42)
    $style = [PetProbe]::GetWindowLong($pet,-20)
    if (($style -band 0x08080088) -ne 0x08080088 -or [PetProbe]::Hit($pet,0,0)) { throw 'Pet transparency or no-activate styles missing.' }
    if ([PetProbe]::Hit($pet,$headX,$headY)) { Write-Output 'PASS Windows pointer hits opaque cat and skips transparent corner' }
    else { Write-Warning 'System desktop obscures the pet. Run PetTests with CQ_PET_HIT_TEST=1 to verify layered hits on an isolated desktop.' }
    [PetProbe]::Click($pet,$headX,$headY)
    [PetProbe]::Click($pet,$headX,$headY)
    Wait-PetState 'one effective tap' { $state.bondPoints -eq 1 } | Out-Null
    Write-Output 'PASS no activation styles and rapid tap grouping'
    [PetProbe]::Post($pet,0x201,$headX,$headY)
    [PetProbe]::Post($pet,0x202,($headX-85),($headY-30))
    Wait-PetState 'drag' { [PetProbe]::Bounds($pet).Top -lt $bounds.top-15 -and $state.bondPoints -eq 1 } | Out-Null
    Open-PetMenu
    Select-PetButton 108 160
    Select-PetButton 108 202
    Select-PetButton 94 74
    Wait-PetState 'small' { [PetProbe]::Bounds($pet).Width -lt $bounds.Width } | Out-Null
    Open-PetMenu
    Select-PetButton 180 74
    Wait-PetState 'large' { [PetProbe]::Bounds($pet).Width -gt $bounds.Width } | Out-Null
    Open-PetMenu
    Select-PetButton 172 116
    Wait-PetState 'always timer' { [PetProbe]::IsWindowVisible($menu) -and [PetProbe]::Bounds($menu).Height -lt 100 } | Out-Null
    Invoke-PetCommand 'reduce-motion' @{enabled=$true}
    Wait-PetState 'preference write' { $state.reduceMotion -and (Read-PetJson 'windows-pet.json').placement.size -eq 2 } | Out-Null
    Write-Output 'PASS drag, profile and back, three sizes, always timer, reduced motion'
    Invoke-PetCommand 'configure' @{mode=1;focusMinutes=25;restMinutes=5}
    Open-PetMenu
    Select-PetButton 100 28
    $running = Wait-PetState 'stopwatch started from pet' { $state.phase -eq 'Focusing' -and $state.mode -eq 1 }
    $session = $running.sessionId
    [PetProbe]::Post($main,0x10,0,0)
    $hidden = Wait-PetState 'close to tray' { $state.inTray -and ![PetProbe]::IsWindowVisible($main) }
    Wait-PetState 'background timer' {
        $state.inTray -and $state.floatingPetOpen -and $state.sessionId -eq $session -and
        $state.elapsed -gt $hidden.elapsed+1 -and [PetProbe]::IsWindowVisible($pet)
    } | Out-Null
    # Recreate only our icon, without restarting the user's Explorer.
    [PetProbe]::Post($tray,[PetProbe]::RegisterWindowMessage('TaskbarCreated'),0,0)
    Wait-PetState 'tray icon re-registered' {
        $state.inTray -and $state.notificationsRegistered -and $state.elapsed -gt $hidden.elapsed+2
    } | Out-Null
    $probeDir = Join-Path $folder 'wake'
    [IO.Directory]::CreateDirectory($probeDir) | Out-Null
    $probeArgs = $argsList.Replace($folder,$probeDir)
    $probe = Start-Process -FilePath $exe -WorkingDirectory $build -ArgumentList $probeArgs -WindowStyle Hidden -PassThru
    try {
        Wait-PetState 'second launch restores existing window' {
            !$state.inTray -and [PetProbe]::IsWindowVisible($main) -and $state.sessionId -eq $session
        } 45 | Out-Null
        if (!$probe.WaitForExit(15000) -or $probe.ExitCode -ne 0 -or
            (Test-Path -LiteralPath (Join-Path $probeDir 'smoke-result.json'))) {
            throw 'Second launch did not stop before opening its player store.'
        }
    } finally {
        if (!$probe.HasExited) { $probe.Kill(); $probe.WaitForExit() }
        $probe.Dispose()
    }
    Write-Output 'PASS Explorer recovery message and relaunch restored the original session'
    [PetProbe]::Post($main,0x10,0,0)
    Wait-PetState 'return to tray' { $state.inTray -and ![PetProbe]::IsWindowVisible($main) } | Out-Null
    Open-PetMenu
    Select-PetButton 100 204
    Wait-PetState 'hidden pet retains tray' { !$state.widgetOpen -and $state.inTray -and $state.notificationsRegistered } | Out-Null
    [PetProbe]::Post($tray,0x8047,0x400,1)
    Wait-PetState 'tray restores the Unity player' {
        !$state.inTray -and !$state.notificationsRegistered -and [PetProbe]::IsWindowVisible($main)
    } | Out-Null
    Write-Output 'PASS close to tray, background Focus, hidden cat, restore with reminders disabled'
    Invoke-PetCommand 'widget'
    $pet = [PetProbe]::Find('CatQuest.FloatingPet')
    $menu = [PetProbe]::Find('CatQuest.PetControls')
    Wait-PetState 'remembered large pet' { [PetProbe]::Bounds($pet).Width -gt $bounds.Width } | Out-Null
    Invoke-PetCommand 'pet-mode' @{enabled=$false}
    Wait-PetState 'training window' {
        $view = Join-Path $state.companionDirectory 'companion-window.json'
        if (!(Test-Path -LiteralPath $view)) { return $false }
        try { $training = Get-Content -Raw -LiteralPath $view | ConvertFrom-Json }
        catch [IO.IOException] { return $false }
        !$state.desktopMode -and $state.widgetOpen -and $state.sessionId -eq $session -and
        $training.nativeVisible -and $training.noPlayerStore -and $training.connected -and $training.phase -eq 'Focusing' -and
        [PetProbe]::Find('CatQuest.FloatingPet') -eq [IntPtr]::Zero
    } 60 | Out-Null
    Invoke-PetCommand 'pet-mode' @{enabled=$true}
    $returned = Wait-PetState 'return to desktop pet' {
        if (!$state.floatingPetOpen -or $state.sessionId -ne $session -or $state.phase -ne 'Focusing') { return $false }
        try { $view = [IO.File]::ReadAllText((Join-Path $state.companionDirectory 'companion-window.json')) | ConvertFrom-Json }
        catch [IO.IOException] { return $false }
        $view.connected -and !$view.nativeVisible
    }
    # The old training window can still send a late request over its original pipe.
    $request = Join-Path $returned.companionDirectory 'pipe-command.request'
    $hide = @{action='hide';ownerId=$returned.ownerId;sessionId=$session;requestId='stale-hide';viewRevision=1}
    [IO.File]::WriteAllText($request+'.pending',($hide | ConvertTo-Json -Compress),$utf8)
    [IO.File]::Move($request+'.pending',$request)
    Wait-PetState 'stale hide ignored' {
        !(Test-Path -LiteralPath $request) -and $state.floatingPetOpen -and $state.elapsed -gt $returned.elapsed+1
    } | Out-Null
    Write-Output 'PASS hidden trainer has no player store and cannot hide the new pet'
    $pet = [PetProbe]::Find('CatQuest.FloatingPet')
    $menu = [PetProbe]::Find('CatQuest.PetControls')
    Invoke-PetCommand 'advance' @{seconds=600}
    Open-PetMenu
    Select-PetButton 108 28
    Wait-PetState 'confirm end' { [PetProbe]::Bounds($menu).Height / [PetProbe]::Bounds($menu).Width -gt .5 -and [PetProbe]::Bounds($menu).Height -lt [PetProbe]::Bounds($menu).Width } | Out-Null
    Select-PetButton 108 62
    Wait-PetState 'keep focusing' { $state.phase -eq 'Focusing' } | Out-Null
    Open-PetMenu
    Select-PetButton 108 28
    Select-PetButton 108 105
    Wait-PetState 'end from pet' { $state.phase -eq 'Finished' -and $state.bondPoints -eq 3 } | Out-Null
    Write-Output 'PASS stopwatch retained across both switches, confirmation and single settlement'
    Invoke-PetCommand 'configure' @{mode=0;focusMinutes=25;restMinutes=5}
    Open-PetMenu
    Select-PetButton 100 28
    Wait-PetState 'Pomodoro start' { $state.phase -eq 'Focusing' -and $state.mode -eq 0 } | Out-Null
    Invoke-PetCommand 'advance' @{seconds=1500}
    Wait-PetState 'Pomodoro saved' { $state.phase -eq 'Resting' -and $state.bondPoints -eq 7 } | Out-Null
    Open-PetMenu
    Select-PetButton 100 28
    Wait-PetState 'finish rest' { $state.phase -ne 'Resting' } | Out-Null
    Invoke-PetCommand 'configure' @{mode=2;focusMinutes=10;restMinutes=5}
    Open-PetMenu
    Select-PetButton 100 28
    Wait-PetState 'Countdown start' { $state.phase -eq 'Focusing' -and $state.mode -eq 2 } | Out-Null
    Invoke-PetCommand 'fail-settlement' @{seconds=600}
    Wait-PetState 'failed settlement' { $state.phase -eq 'Saving' -and $state.bondPoints -eq 7 } | Out-Null
    Start-Sleep -Milliseconds 450
    Open-PetMenu
    Select-PetButton 100 28
    Wait-PetState 'successful retry' { $state.phase -eq 'Finished' -and $state.bondPoints -eq 9 } | Out-Null
    Write-Output 'PASS Countdown save failure leaves points unchanged, retry pays once'
    Invoke-PetCommand 'shutdown-widget'
    Wait-PetState 'update shutdown' { !$state.widgetOpen -and [PetProbe]::Find('CatQuest.FloatingPet') -eq [IntPtr]::Zero } | Out-Null
    Invoke-PetCommand 'resume-widget'
    Wait-PetState 'failed update restores pet' { $state.floatingPetOpen } 45 | Out-Null
    Write-Output 'PASS Pomodoro completion, finish rest, update shutdown and recovery'
    # A full exit while enabled remembers the pet and its placement on relaunch.
    Write-PetJson 'smoke-command.json' @{action='quit';requestId='restart'}
    if (!$player.WaitForExit(18000) -or $player.ExitCode -ne 0) { throw 'Player did not quit cleanly.' }
    $firstLog = $log
    $log = Join-Path $folder 'Reopened.log'
    $player = Start-Process -FilePath $exe -WorkingDirectory $build -ArgumentList $argsList.Replace($firstLog,$log) -WindowStyle Hidden -PassThru
    [PetProbe]::Owner = $player.Id
    Wait-PetState 'reopen' {
        $state.requestId -ne 'restart' -and $state.floatingPetOpen -and $state.bondPoints -eq 9 -and
        [PetProbe]::Find('CatQuest.FloatingPet') -ne [IntPtr]::Zero
    } 60 | Out-Null
    $main = [PetProbe]::Find('UnityWndClass')
    $restored = Read-PetJson 'windows-pet.json'
    if ($restored.placement.size -ne 2 -or $restored.placement.alwaysShowTimer -ne 1) {
        throw 'Size or timer mode lost after relaunch.'
    }
    Write-Output 'PASS reopen with previous placement, size, timer and saved bond'
    Invoke-PetCommand 'close-widget'
    Wait-PetState 'close with no pet' { !$state.widgetOpen -and !$state.notificationsRegistered } | Out-Null
    Invoke-PetCommand 'focus-guide'
    Wait-PetState 'Focus guide' { $state.tutorialTopic -eq 'focus-step-0' } | Out-Null
    foreach ($step in @(1,2,3,4,5,7,8)) {
        Invoke-PetCommand 'guide-next'
        Wait-PetState "Focus step $step" { $state.tutorialTopic -eq "focus-step-$step" } | Out-Null
    }
    Invoke-PetCommand 'guide-finish'
    Write-Output 'PASS Pet Widget guide reached with complete text'
    [PetProbe]::Post($main,0x10,0,0)
    if (!$player.WaitForExit(20000)) { throw 'Main player did not exit after closing with pet off.' }
    if ($player.ExitCode -ne 0) { throw "Unexpected player exit $($player.ExitCode)" }
    if (Select-String -LiteralPath @($firstLog,$log) -Pattern 'Exception:|NullReferenceException|DllNotFoundException|EntryPointNotFoundException' -Quiet) {
        throw "Runtime exception in $log"
    }
    Write-Output 'PASS ordinary close with pet disabled'
} finally {
    [PetProbe]::SetThreadDpiAwarenessContext($context) | Out-Null
    if ($player -and !$player.HasExited) {
        if (!(Test-Path -LiteralPath (Join-Path $folder 'smoke-command.json'))) {
            Write-PetJson 'smoke-command.json' @{action='quit';requestId='cleanup'}
        }
        if (!$player.WaitForExit(10000)) { $player.Kill() }
    }
}
