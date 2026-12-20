@echo off
setlocal

rem Starts the local Qwen3-VL vision server for PdfInsight (port 8080).
rem Uses the CUDA build of llama.cpp (sm_120a) which properly supports the
rem RTX 5060 Ti (Blackwell). The old msys64/OpenCL build did not support
rem this GPU and fell back to CPU.
rem
rem Qwen-VL needs >=1024 image tokens for reliable grounding (see the warning
rem in the server log), hence --image-min-tokens.

set "PORT=8080"
set "MODEL=D:\Models\Qwen3-VL-4B\Qwen3VL-4B-Instruct-Q4_K_M.gguf"
set "MMPROJ=D:\Models\Qwen3-VL-4B\mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf"
set "SERVER=D:\Tools\llama.cpp\build-cuda\bin\llama-server.exe"

rem Ensure the CUDA runtime DLLs are reachable. The build-cuda\bin folder
rem already contains cublas64_13.dll, cublasLt64_13.dll and
rem nvcudart_hybrid64.dll (copied next to the exe), so adding it to PATH
rem is enough; no system-wide changes needed.
set "PATH=D:\Tools\llama.cpp\build-cuda\bin;%PATH%"

rem Fail early with a clear message instead of crashing on the bind step
rem after the model has already been loaded (which wastes ~30s).
netstat -ano | findstr /C:":%PORT%" | findstr /C:"LISTENING" >nul 2>&1
if %errorlevel%==0 (
    echo.
    echo ERROR: port %PORT% is already in use.
    echo.
    echo A llama-server instance is probably already running. To find it:
    echo     netstat -ano ^| findstr :%PORT%
    echo To stop it, then re-run this script:
    echo     taskkill /PID ^<PID^> /F
    echo.
    echo If the instance on %PORT% is already the Qwen3-VL server you want,
    echo you do NOT need to start it again - just run:
    echo     curl http://127.0.0.1:%PORT%/health
    echo.
    exit /b 1
)

if not exist "%MODEL%" (
    echo ERROR: model not found: %MODEL%
    exit /b 1
)
if not exist "%MMPROJ%" (
    echo ERROR: vision projector not found: %MMPROJ%
    exit /b 1
)

if not exist "%SERVER%" (
    echo ERROR: llama-server.exe not found: %SERVER%
    echo Build it first with: tools\build-llama-cuda.bat
    exit /b 1
)

"%SERVER%" ^
  -m "%MODEL%" ^
  --mmproj "%MMPROJ%" ^
  --host 127.0.0.1 --port %PORT% ^
  -ngl 99 --jinja -c 8192 --image-min-tokens 1024