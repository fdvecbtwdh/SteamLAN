@echo off
setlocal
call "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0"
python gen_proxy.py || exit /b 1
ml64 /nologo /c /Fogen\proxy_asm.obj gen\proxy_asm.asm || exit /b 1
cl /nologo /O2 /MT /W4 /GS- /D_CRT_SECURE_NO_WARNINGS /c /Fogen\proxy_main.obj proxy_main.c || exit /b 1
cl /nologo /O2 /MT /W4 /GS- /D_CRT_SECURE_NO_WARNINGS /c /Fogen\hooks.obj hooks.c || exit /b 1
cl /nologo /O2 /MT /W4 /GS- /D_CRT_SECURE_NO_WARNINGS /c /Fogen\crashlog.obj crashlog.c || exit /b 1
cl /nologo /O2 /MT /W4 /GS- /D_CRT_SECURE_NO_WARNINGS /c /Fogen\probe.obj probe.c || exit /b 1
link /nologo /DLL /OUT:gen\steam_api64.dll /DEF:gen\proxy.def gen\proxy_asm.obj gen\proxy_main.obj gen\hooks.obj gen\crashlog.obj gen\probe.obj || exit /b 1
if not exist gen\steam_api64.dll exit /b 1
echo BUILD OK: %cd%\gen\steam_api64.dll
