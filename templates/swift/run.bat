@echo off
setlocal
where swift >nul 2>nul
if errorlevel 1 (
  echo Swift is not installed or is not available in PATH on this Windows machine.
  exit /b 1
)
swift src\main.swift
