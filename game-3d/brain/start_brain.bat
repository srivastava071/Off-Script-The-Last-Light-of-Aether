@echo off
rem Starts the Off Script 3D Brain service on http://127.0.0.1:8765 (mock, or live if .env has keys).
cd /d "%~dp0"
python -m brain
pause
