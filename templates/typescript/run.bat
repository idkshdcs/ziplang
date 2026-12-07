@echo off
setlocal
if not exist node_modules call npm install
call npm run build
if errorlevel 1 exit /b %errorlevel%
call npm start
