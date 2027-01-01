# Документация

<!-- api-coverage -->

В текущих исходниках сверены имена и сигнатуры [пяти сборок .NET 10](../api/README.md).
[Поведение зависит от платформы](compatibility.md).

Microsoft Learn · [Windows Forms](https://learn.microsoft.com/ru-ru/dotnet/desktop/winforms/) · [System.Windows.Forms](https://learn.microsoft.com/ru-ru/dotnet/api/system.windows.forms?view=windowsdesktop-10.0) · [System.Drawing](https://learn.microsoft.com/ru-ru/dotnet/api/system.drawing?view=windowsdesktop-10.0)

## Команды NetForms

| Действие | Команда |
|---|---|
| [Установить шаблоны](install.md) | `dotnet new install NetForms.Templates` |
| [Создать приложение](getting-started.md) | `dotnet new netforms -n MyApp` |
| Запустить приложение | `dotnet run --project MyApp` |
| Добавить форму | `dotnet new netforms-form -n SettingsForm` |
| Добавить элемент управления | `dotnet new netforms-usercontrol -n ColorPicker` |
| Установить конвертер | `dotnet tool install -g NetForms.Convert` |
| [Проверить проект](migrating.md) | `netforms-convert MyApp.csproj` |
| Применить изменения | `netforms-convert MyApp.csproj --apply` |

Добавляйте формы и элементы управления из папки проекта после первой сборки.
Перед `--apply` проверьте отчёт конвертера.
