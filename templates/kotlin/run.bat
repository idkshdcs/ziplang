@echo off
setlocal
where kotlinc >nul 2>nul
if errorlevel 1 (
  echo Kotlin compiler (kotlinc) was not found in PATH.
  exit /b 1
)
kotlinc src\Main.kt -include-runtime -d app.jar
if errorlevel 1 exit /b %errorlevel%
java -jar app.jar
