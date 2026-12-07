@echo off
setlocal
if not exist out mkdir out
javac -d out src\Main.java
if errorlevel 1 exit /b %errorlevel%
java -cp out Main
