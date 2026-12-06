# Руководство разработчика (Contributing)

Спасибо за интерес к развитию **Tahoe Liquid Glass Launcher**! Перед отправкой изменений, пожалуйста, соблюдайте технические ограничения проекта.

## Ключевые ограничения

1. **Строгий C# 5.0 (`.NET Framework 4.x`, `csc.exe`)**
   Проект собирается встроенным системным компилятором `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` без MSBuild/Roslyn/NuGet.
   - **Запрещено** использовать синтаксис C# 6+: интерполяцию строк `$"..."`, null-conditional `?.` / `?[`, `nameof(...)`, `out var`, `using var`, pattern matching `is Type x`, expression-bodied члены `=>`, target-typed `new()`, switch-выражения и кортежи `(a, b)`.
   - Используйте `string.Format`, `IOPath = System.IO.Path`, `delegate { ... }`, `try/finally` для неуправляемых Win32-ресурсов.

2. **Ноль внешних зависимостей**
   Допустимы только стандартные сборки `.NET Framework 4.x` (`PresentationCore`, `PresentationFramework`, `WindowsBase`, `System.Xaml`, `System.Drawing`, `System.Data`, `System.Xml`, `System.Web.Extensions`) и нативные Win32/COM/WinRT P/Invoke-вызовы.

3. **Архитектурные соглашения**
   - Новые окна и темы реализуют интерфейс `IThemeRefreshable` (`ApplyThemeVisuals()`).
   - Статические замороженные кисти и эффекты создаются через `LiquidGlassTheme.CreateFrozenBrush` / `CreateFrozenLinearBrush` / `CreateFrozenGlow` / `Freeze`.
   - Работа с `.lnk` ярлыками, иконками оболочки, буфером обмена и именами Win32-классов ведётся через `ShellLinkHelper`, `ShellIconHelper`, `ClipboardUtil` и `NativeMethods.GetClassNameSafe`.
   - Логика `ShellController` разделена по `partial`-файлам (`ShellController.cs`, `Catalog`, `Dock`, `Fullscreen`, `Spaces`).

## Сборка и строгая проверка

```powershell
# Обычная сборка MacOSTahoe.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Строгая проверка компилятором с /warn:4 /warnaserror+ (должно быть 0 предупреждений)
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$srcFiles = (Get-ChildItem -Path .\src -Recurse -Filter *.cs).FullName
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe /warn:4 /warnaserror+ /codepage:65001 /utf8output "/out:$env:TEMP\tahoe_check.exe" "/r:$wpfDir\PresentationCore.dll" "/r:$wpfDir\PresentationFramework.dll" "/r:$wpfDir\WindowsBase.dll" /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Drawing.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Data.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xml.dll /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll $srcFiles
```

## Перед отправкой PR / коммита
- Проверьте, что сборка через `build.ps1` и строгий `/warn:4 /warnaserror+` проходят с кодом `0`.
- Не включайте локальный `config.json`, логи и временные файлы в коммит.
