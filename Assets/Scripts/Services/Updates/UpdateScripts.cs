namespace Commander.Services
{
    /// <summary>What <see cref="AppPlace"/> runs after the app was closed. Both get their paths as variables.</summary>
    internal static class UpdateScripts
    {
        /// <summary>For the shell of a Mac. The app is one folder, so it is moved in one step.</summary>
        public const string Mac = @"tries=0
while kill -0 ""$MAGICFN_PROCESS"" 2>/dev/null; do
  tries=$((tries + 1))
  if [ $tries -gt 600 ]; then exit 1; fi
  sleep 0.2
done

rm -rf ""$MAGICFN_OLD""
if mv ""$MAGICFN_APP"" ""$MAGICFN_OLD"" && mv ""$MAGICFN_NEW"" ""$MAGICFN_APP""; then
  rm -rf ""$MAGICFN_OLD"" ""$MAGICFN_FAILED""
else
  if [ -d ""$MAGICFN_OLD"" ] && [ ! -e ""$MAGICFN_APP"" ]; then mv ""$MAGICFN_OLD"" ""$MAGICFN_APP""; fi
  echo ""$MAGICFN_VERSION"" > ""$MAGICFN_FAILED""
fi
if [ ""$MAGICFN_RESTARTS"" = yes ]; then open ""$MAGICFN_APP""; fi
";

        /// <summary>
        /// For the command prompt of Windows. Only what is in the new version is exchanged, piece by piece, because people may
        /// keep other files in the same folder. A piece that is in use is tried again for a while, since a virus scanner may
        /// be looking at it. Whether a step worked is seen from the files, because mkdir and move do not always say it.
        /// </summary>
        public const string Windows = @"@echo off
setlocal DisableDelayedExpansion
set /a tries=0
:wait
tasklist /fi ""PID eq %MAGICFN_PROCESS%"" /nh 2>nul | find "" %MAGICFN_PROCESS% "" >nul
if errorlevel 1 goto closed
set /a tries+=1
if %tries% geq 120 exit /b 1
ping -n 2 127.0.0.1 >nul
goto wait

:closed
if exist ""%MAGICFN_OLD%"" rmdir /s /q ""%MAGICFN_OLD%""
mkdir ""%MAGICFN_OLD%"" 2>nul
if not exist ""%MAGICFN_OLD%\"" goto failed
for /f ""delims="" %%F in ('dir /b /a ""%MAGICFN_NEW%""') do (
  set ""piece=%%F""
  call :exchange
  if errorlevel 1 goto undo
)
if not exist ""%MAGICFN_APP%\%MAGICFN_PROGRAM%"" goto undo
rmdir /s /q ""%MAGICFN_OLD%""
del /q ""%MAGICFN_FAILED%"" 2>nul
goto finish

:undo
for /f ""delims="" %%F in ('dir /b /a ""%MAGICFN_OLD%""') do (
  set ""piece=%%F""
  call :return
)
:failed
>""%MAGICFN_FAILED%"" echo %MAGICFN_VERSION%
:finish
if ""%MAGICFN_RESTARTS%""==""yes"" start """" /d ""%MAGICFN_APP%"" ""%MAGICFN_APP%\%MAGICFN_PROGRAM%""
exit /b 0

:exchange
if not exist ""%MAGICFN_APP%\%piece%"" goto bring
set /a tries=0
:take
move /y ""%MAGICFN_APP%\%piece%"" ""%MAGICFN_OLD%\%piece%"" >nul 2>nul
if not exist ""%MAGICFN_APP%\%piece%"" goto bring
set /a tries+=1
if %tries% geq 20 exit /b 1
ping -n 2 127.0.0.1 >nul
goto take
:bring
move /y ""%MAGICFN_NEW%\%piece%"" ""%MAGICFN_APP%\%piece%"" >nul 2>nul
if exist ""%MAGICFN_NEW%\%piece%"" exit /b 1
exit /b 0

:return
if exist ""%MAGICFN_APP%\%piece%\"" (rmdir /s /q ""%MAGICFN_APP%\%piece%"") else del /q ""%MAGICFN_APP%\%piece%"" 2>nul
move /y ""%MAGICFN_OLD%\%piece%"" ""%MAGICFN_APP%\%piece%"" >nul 2>nul
exit /b 0
";
    }
}
