@echo off
"%~dp0venv\Scripts\python.exe" -X utf8 "%~dp0app\webview2.py" %*
exit /b %errorlevel%
