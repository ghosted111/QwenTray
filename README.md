# QwenTray

A small Windows tray app that shows what Ollama is doing.

## What it shows

The tray icon changes with Ollama's state:

| Icon | State |
|------|-------|
| Red with X | Ollama offline |
| Dark with dash | No model loaded |
| Gold with pause | Model loaded, idle |
| Green with play | Processing (estimated from Ollama's CPU/GPU use) |

Left- or right-click the icon to see the loaded models and unload any of them (runs `ollama stop <model>`). The menu also shows which T3 Code providers are running.

The app checks `http://127.0.0.1:11434/api/ps` every 1.2 seconds and writes the current status to `%LOCALAPPDATA%\QwenTray\status.txt`.

## Build

Uses the C# compiler that comes with Windows (.NET Framework 4.x). There is nothing to install:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll QwenTray.cs
```

## Run at startup

Copy `QwenTray.exe` to `%LOCALAPPDATA%\QwenTray\` and put a shortcut to it in `shell:startup`.
