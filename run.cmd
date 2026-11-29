@echo off
setlocal
set "ROOT=%~dp0"
for /d %%D in ("%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_*") do (
    if exist "%%D\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" (
        set "GODOT=%%D\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
    )
)
if not defined GODOT (
    echo Godot 4.7.2 .NET not found.
    pause
    exit /b 1
)

set "ARGS=--dev-strokes --dev-diag"
if /i "%~1"=="fast" (
    set "ARGS=%ARGS% --dev-fast --dev-rich"
    shift /1
) else if /i "%~1"=="rich" (
    set "ARGS=%ARGS% --dev-rich"
    shift /1
) else if /i "%~1"=="perf" (
    set "ARGS=--dev-perf --dev-window-mode=cycle --dev-cycle-seconds=2 --dev-flicker-probe --dev-probe-region=full --dev-perf-seconds=121 --no-save"
    shift /1
) else if /i "%~1"=="story" (
    set "ARGS=%ARGS% --dev-story --no-save"
    shift /1
)

"%GODOT%" --path "%ROOT%game" -- %ARGS% %1 %2 %3 %4 %5 %6 %7 %8 %9
