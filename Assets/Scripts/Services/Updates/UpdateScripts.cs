namespace Commander.Services
{
    /// <summary>What <see cref="AppPlace"/> runs after the app was closed. Both get their paths as variables.</summary>
    internal static class UpdateScripts
    {
        /// <summary>For the shell of a Mac. The app is one folder, so it is moved in one step.</summary>
        public const string Mac = @"tries=0
while kill -0 ""$MANAFN_PROCESS"" 2>/dev/null; do
  tries=$((tries + 1))
  if [ $tries -gt 600 ]; then exit 1; fi
  sleep 0.2
done

rm -rf ""$MANAFN_OLD""
if mv ""$MANAFN_APP"" ""$MANAFN_OLD"" && mv ""$MANAFN_NEW"" ""$MANAFN_APP""; then
  rm -rf ""$MANAFN_OLD"" ""$MANAFN_FAILED""
else
  if [ -d ""$MANAFN_OLD"" ] && [ ! -e ""$MANAFN_APP"" ]; then mv ""$MANAFN_OLD"" ""$MANAFN_APP""; fi
  echo ""$MANAFN_VERSION"" > ""$MANAFN_FAILED""
fi
if [ ""$MANAFN_RESTARTS"" = yes ]; then open ""$MANAFN_APP""; fi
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
tasklist /fi ""PID eq %MANAFN_PROCESS%"" /nh 2>nul | find "" %MANAFN_PROCESS% "" >nul
if errorlevel 1 goto closed
set /a tries+=1
if %tries% geq 120 exit /b 1
ping -n 2 127.0.0.1 >nul
goto wait

:closed
if exist ""%MANAFN_OLD%"" rmdir /s /q ""%MANAFN_OLD%""
mkdir ""%MANAFN_OLD%"" 2>nul
if not exist ""%MANAFN_OLD%\"" goto failed
for /f ""delims="" %%F in ('dir /b /a ""%MANAFN_NEW%""') do (
  set ""piece=%%F""
  call :exchange
  if errorlevel 1 goto undo
)
if not exist ""%MANAFN_APP%\%MANAFN_PROGRAM%"" goto undo
rmdir /s /q ""%MANAFN_OLD%""
del /q ""%MANAFN_FAILED%"" 2>nul
goto finish

:undo
for /f ""delims="" %%F in ('dir /b /a ""%MANAFN_OLD%""') do (
  set ""piece=%%F""
  call :return
)
:failed
>""%MANAFN_FAILED%"" echo %MANAFN_VERSION%
:finish
if ""%MANAFN_RESTARTS%""==""yes"" start """" /d ""%MANAFN_APP%"" ""%MANAFN_APP%\%MANAFN_PROGRAM%""
exit /b 0

:exchange
if not exist ""%MANAFN_APP%\%piece%"" goto bring
set /a tries=0
:take
move /y ""%MANAFN_APP%\%piece%"" ""%MANAFN_OLD%\%piece%"" >nul 2>nul
if not exist ""%MANAFN_APP%\%piece%"" goto bring
set /a tries+=1
if %tries% geq 20 exit /b 1
ping -n 2 127.0.0.1 >nul
goto take
:bring
move /y ""%MANAFN_NEW%\%piece%"" ""%MANAFN_APP%\%piece%"" >nul 2>nul
if exist ""%MANAFN_NEW%\%piece%"" exit /b 1
exit /b 0

:return
if exist ""%MANAFN_APP%\%piece%\"" (rmdir /s /q ""%MANAFN_APP%\%piece%"") else del /q ""%MANAFN_APP%\%piece%"" 2>nul
move /y ""%MANAFN_OLD%\%piece%"" ""%MANAFN_APP%\%piece%"" >nul 2>nul
exit /b 0
";
    }
}
