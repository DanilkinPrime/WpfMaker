# WPF Visual Designer

A WPF app (.NET 8) for building WPF UIs visually and writing the code-behind next to them.

## Features
- **Design tab**: drag controls from the toolbox (or double-click), move/resize with handles, arrow-key nudge (Shift = 10px), snap to 8px grid.
- **Property grid**: Name, position, size, colors, fonts, content/text, items (ComboBox/ListBox), etc. Empty form selection edits the window (title, size, background).
- **Events**: type a handler name in an `on Click` row and a stub is added to the code-behind automatically.
- **XAML tab**: live XAML; edit it and press *Apply to designer*.
- **Code-behind (C#) tab**: edit `MainWindow.xaml.cs`.
- **Undo/Redo** (Ctrl+Z / Ctrl+Y), Delete, Duplicate (Ctrl+D), front/back.
- **Open / Save**: `.xaml` plus `.xaml.cs` side by side.
- **Export project**: writes a full buildable .NET 8 WPF project, including its own GitHub Actions workflow.

## Build locally
```
dotnet build WpfDesigner/WpfDesigner.csproj -c Release
dotnet run --project WpfDesigner/WpfDesigner.csproj
```
Requires Windows and the .NET 8 SDK.

## GitHub Actions
`.github/workflows/build.yml` runs on `windows-latest` with .NET 8: restore, build, publish a
self-contained single-file `win-x64` exe, upload it as an artifact. Pushing a tag like `v1.0.0` also
creates a GitHub release with a zip.

```
git tag v1.0.0 && git push --tags
```

## Notes
- The designer uses a `Canvas` (absolute positioning). Imported XAML must be a `Window` or `Canvas` with controls directly inside.
- Supported controls: Button, Label, TextBlock, TextBox, CheckBox, RadioButton, ComboBox, ListBox, Slider, ProgressBar, PasswordBox, DatePicker, GroupBox, Border, Rectangle, Ellipse. Add more in `Core/ElementFactory.cs`.
