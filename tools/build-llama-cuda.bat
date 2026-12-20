@echo off
rem Configure + build llama.cpp with CUDA for RTX 5060 Ti (sm_120, Blackwell).
rem
rem Hardware target : NVIDIA GeForce RTX 5060 Ti, compute capability 12.0
rem Toolchain       : CUDA 13.5 (nvcc), MSVC 14.51 (Visual Studio 18), Ninja
rem
rem The CUDA backend needs MSVC as the nvcc host compiler on Windows; the
rem MinGW/UCRT64 gcc cannot be used as an nvcc host. vcvars64.bat sets up the
rem MSVC environment (PATH/INCLUDE/LIB) that cl.exe and nvcc require.

setlocal

set "SRC=D:\Tools\llama.cpp"
set "BUILD=D:\Tools\llama.cpp\build-cuda"
set "VCVARS=C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat"
set "CUDA=C:\Program Files\NVIDIA GPU Computing Toolkit\CUDA\v13.5"
rem Use the native Windows cmake/ninja bundled with Visual Studio.
rem C:\msys64\usr\bin\cmake.exe is a POSIX binary and mangles D:\... paths.
set "CMAKE=C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
set "NINJA=C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja\ninja.exe"

if not exist "%VCVARS%" (
    echo ERROR: vcvars64.bat not found at "%VCVARS%"
    exit /b 1
)
if not exist "%CUDA%\bin\nvcc.exe" (
    echo ERROR: nvcc not found at "%CUDA%\bin\nvcc.exe"
    exit /b 1
)

call "%VCVARS%" >nul 2>&1
if errorlevel 1 (
    echo ERROR: failed to initialize the MSVC environment.
    exit /b 1
)

rem Prepend the VS Ninja and CUDA bin to PATH so CMake picks the right ninja
rem (C:\Python314\Scripts\ninja.exe is a broken/different copy that fails here).
for %%i in ("%NINJA%") do set "NINJA_DIR=%%~dpi"
set "PATH=%NINJA_DIR%\..;%CUDA%\bin;%PATH%"

rem Make absolutely sure CMake uses the VS ninja, not the Python314 Scripts copy.
set "CMAKE_PROGRAM=%NINJA%"
set "NINJA_PATH=%NINJA_DIR%\.."

echo === Configuring (CUDA 13.5, sm_120a) ===
"%CMAKE%" -S "%SRC%" -B "%BUILD%" -G Ninja ^
  -DCMAKE_MAKE_PROGRAM="%NINJA%" ^
  -DCMAKE_BUILD_TYPE=Release ^
  -DCMAKE_C_COMPILER=cl ^
  -DCMAKE_CXX_COMPILER=cl ^
  -DGGML_CUDA=ON ^
  -DCMAKE_CUDA_ARCHITECTURES=120a-real ^
  -DCMAKE_CUDA_COMPILER="%CUDA%\bin\nvcc.exe" ^
  -DLLAMA_CURL=OFF ^
  -DLLAMA_TOOLS=ON ^
  -DBUILD_SHARED_LIBS=OFF ^
  -DCMAKE_POSITION_INDEPENDENT_CODE=ON
if errorlevel 1 (
    echo ERROR: cmake configure failed.
    exit /b 1
)

echo === Building (this takes a while) ===
"%NINJA%" -C "%BUILD%" llama-server llama-cli llama-quantize
if errorlevel 1 (
    echo ERROR: build failed.
    exit /b 1
)

echo === Done ===
dir /b "%BUILD%\bin\llama-server.exe" "%BUILD%\bin\llama-cli.exe" 2>nul