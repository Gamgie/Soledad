@echo off
rem Applies RootMap_Paint.png to the Act 4 root particles (see paint_roots.py). First run: creates RootMap_Paint.png.
setlocal
set "BLENDER="
for /d %%D in ("%ProgramFiles%\Blender Foundation\Blender *") do if exist "%%D\blender.exe" set "BLENDER=%%D\blender.exe"
if not defined BLENDER (
  echo Blender not found in "%ProgramFiles%\Blender Foundation"
  pause
  exit /b 1
)
"%BLENDER%" -b --factory-startup --python "%~dp0paint_roots.py"
pause
