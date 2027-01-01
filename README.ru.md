<p align="center"><img src="eng/branding/icon-128.png" width="96" alt="Логотип NetForms"></p>

<h1 align="center">NetForms</h1>

<p align="center"><b>Windows Forms для Windows и Linux.</b><br>
<a href="https://go-forms.github.io/.NetForms/ru/"><b>Сайт</b></a> ·
<a href="https://go-forms.github.io/.NetForms/ru/docs/">Документация</a> ·
<a href="https://go-forms.github.io/.NetForms/ru/docs/install.html">Установка</a> ·
<a href="README.md">English</a></p>

<p align="center">
<a href="https://github.com/Go-Forms/.NetForms/actions/workflows/ci.yml"><img src="https://github.com/Go-Forms/.NetForms/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
<a href="https://www.nuget.org/packages/NetForms"><img src="https://img.shields.io/nuget/vpre/NetForms?label=NuGet" alt="NuGet"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT"></a>
</p>

NetForms реализует API Windows Forms на .NET 10. Можно сохранить `Program.cs`, `MainForm.cs` и
`MainForm.Designer.cs`. За окна отвечает Avalonia, за отрисовку элементов управления — SkiaSharp.

```diff
-    <TargetFramework>net8.0-windows</TargetFramework>
-    <UseWindowsForms>true</UseWindowsForms>
+    <TargetFramework>net10.0</TargetFramework>
+    <PackageReference Include="NetForms" Version="0.2.0" />
```

Конвертер меняет файл проекта и показывает зависимости от Windows. Запустите
`netforms-convert MyApp.csproj`, чтобы проверить изменения до применения `--apply`.

| Витрина контролов — одни и те же пиксели на Windows и Linux | Проект WinForms из Visual Studio после `netforms-convert`, запущенный на Linux |
|---|---|
| ![Витрина](docs/images/gallery-controls.png) | ![HelloForms на Linux из пакета NuGet](docs/images/hello-linux.png) |

## Как получить

Всё берётся из NuGet.

```sh
# новое приложение
dotnet new install NetForms.Templates::0.2.0
dotnet new netforms -n MyApp && cd MyApp && dotnet run

# готовое WinForms-приложение
dotnet tool install -g NetForms.Convert
netforms-convert MyApp.csproj --apply
```

Нужен .NET 10 SDK, на Linux — несколько системных библиотек. Пошагово для Windows, Ubuntu, Debian, Fedora,
Astra Linux, РЕД ОС и ALT: **[Установка и настройка](https://go-forms.github.io/.NetForms/ru/docs/install.html)**.

Визуальный дизайнер: **NetForms Designer** для VS Code (Marketplace и Open VSX) — см. [designer/](designer/README.md).

![Дизайнер в VS Code](docs/images/designer-ru.png)

## Документация

[Команды и покрытие API](https://go-forms.github.io/.NetForms/ru/docs/) · [Перенос проекта](docs/ru/migrating.md) ·
[Редактор форм](docs/ru/designer.md) · [Библиотеки элементов управления](docs/ru/control-libraries.md) ·
[Пример для трёх платформ](samples/Portable/README.md)

## Совместимость текущих исходников

При [сверке API](docs/api/README.md) с .NET 10 совпали **1 429 из 1 429 типов** и
**16 434 из 16 434 объявлений** пяти сборок. В подсчёт входят защищённые вложенные типы,
дополнительный пакет `NetForms.WindowsForms.Design` и интерфейсы доступности Microsoft.
Справочник по API доступен на [Microsoft Learn](https://learn.microsoft.com/ru-ru/dotnet/api/system.windows.forms?view=windowsdesktop-10.0).

Перед переносом проверьте [ограничения платформ](docs/ru/compatibility.md), особенно для Win32, ActiveX,
печати и встроенного браузера. [Проверка исходного кода](docs/api/usage.md) охватывает 63 набора файлов C#.
В опубликованных пакетах часть изменений может ещё отсутствовать.

## Репозиторий

```
src/NetForms                  System.Windows.Forms: Control, Form, Application, контролы
src/NetForms.Drawing          System.Drawing на SkiaSharp
src/NetForms.Platform*        платформенный слой (Avalonia 12)
src/NetForms.Design*          хост дизайнера: чтение и запись InitializeComponent через Roslyn
src/NetForms.WindowsForms.Design   дополнительный API для редакторов и сериализации
src/NetForms.ExtraControls    дополнительные контролы (NuGet-пакет NetForms.ExtraControls)
designer/                     расширение VS Code
templates/                    шаблоны dotnet new (пакет NuGet NetForms.Templates)
tools/NetForms.Convert        конвертер WinForms → NetForms (netforms-convert)
tests/                        golden-отрисовка, поведение, дифф-тесты против WinForms, корпус
site/                         сайт; docs/ собирается в него
docs/PLAN.md                  архитектура, дорожная карта, журнал решений
```

Сборка и тесты: `dotnet test NetForms.slnx`; расширение: `cd designer && npm ci && npm test`; сайт:
`cd site && npm ci && npm run build`. Выпуск происходит, когда в `main` меняется `<Version>`:
[docs/RELEASING.md](docs/RELEASING.md).

Лицензия MIT — см. [LICENSE](LICENSE) и [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
