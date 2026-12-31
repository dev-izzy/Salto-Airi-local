@echo off
cd /d "%~dp0windows"
taskkill /im Salto.exe /f >nul 2>&1
py -m pip install --user --upgrade faster-whisper edge-tts
echo Baixando a escuta...
py ouvir.py --baixar
echo Baixando a IA...
ollama pull qwen3:4b
powershell -NoProfile -ExecutionPolicy Bypass -File compilar.ps1
if exist Salto.exe start "" Salto.exe
pause
