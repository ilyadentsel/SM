# SM

Create and update steel material schedules by phase in Tekla Structures 2020.

Review assembly categories, check steel weights and preview changes before updating a drawing. The interface is in Russian.

## Run

1. Download the [latest release](https://github.com/ilyadentsel/SM/releases/latest) and extract the ZIP on Windows.
2. Open your model in Tekla Structures 2020 and run `FastSM.exe`. Select a phase with **Выбор стадии** and review **Проверить**.
3. In a drawing, use **Указать точку** to place the top-left corner or **Обновить СМ** to compare and update an existing schedule.

Keep the generated DXF and its companion files together in the model's FastSM directory. Review automatic category assignments before use. Some rules depend on phase numbers, Russian assembly names and mark prefixes.

## Build and test

The build expects Tekla Structures 2020 under `C:\TeklaStructures\2020.0`, including Organizer, and the 64-bit .NET Framework C# compiler. Run in PowerShell from the repository root.

```powershell
.\build.cmd
.\FastSM.exe test
```

The offline test uses synthetic weights and writes test DXF files locally.

## Optional ribbon buttons

Close Tekla before running `InstallSM.ps1`. The script copies FastSM to the current user's local application folder, installs macros in the Tekla environment and updates the Full configuration ribbons. It requires an existing model ribbon XML and write access to the macro folders. Back up your customizations first.
