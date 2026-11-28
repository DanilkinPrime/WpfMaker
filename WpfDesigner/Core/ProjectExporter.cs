using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace WpfDesigner.Core;

/// <summary>Writes a complete, buildable .NET 8 WPF project (with its own GitHub Actions workflow).</summary>
public static class ProjectExporter
{
    public static string Sanitize(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        if (sb.Length == 0 || char.IsDigit(sb[0])) sb.Insert(0, '_');
        return sb.ToString();
    }

    public static void Export(string dir, string projectName, string windowXaml, string codeBehind)
    {
        var name = Sanitize(projectName);
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.Combine(dir, ".github", "workflows"));

        string T(string s) => s.Replace("__NAME__", name).Replace("__NS__", name);
        void W(string rel, string content) =>
            File.WriteAllText(Path.Combine(dir, rel), content, new UTF8Encoding(false));

        // keep the code-behind namespace in sync with x:Class
        codeBehind = Regex.Replace(codeBehind, @"namespace\s+[\w.]+", "namespace " + name, RegexOptions.None, TimeSpan.FromSeconds(1));

        W(name + ".csproj", T(Templates.Csproj));
        W("App.xaml", T(Templates.AppXaml));
        W("App.xaml.cs", T(Templates.AppCs));
        W("MainWindow.xaml", windowXaml);
        W("MainWindow.xaml.cs", codeBehind);
        W("global.json", Templates.GlobalJson);
        W(".gitignore", Templates.GitIgnore);
        W(Path.Combine(".github", "workflows", "build.yml"), T(Templates.Workflow));
    }
}

internal static class Templates
{
    public const string Csproj = """
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseWPF>true</UseWPF>
    <RootNamespace>__NS__</RootNamespace>
  </PropertyGroup>

</Project>
""";

    public const string AppXaml = """
<Application x:Class="__NS__.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             StartupUri="MainWindow.xaml">
    <Application.Resources />
</Application>
""";

    public const string AppCs = """
using System.Windows;

namespace __NS__;

public partial class App : Application
{
}
""";

    public const string GlobalJson = """
{
  "sdk": {
    "version": "8.0.100",
    "rollForward": "latestFeature"
  }
}
""";

    public const string GitIgnore = "bin/\nobj/\npublish/\n.vs/\n*.user\n";

    public const string Workflow = """
name: Build

on:
  push:
    branches: [ main, master ]
    tags: [ 'v*' ]
  pull_request:
  workflow_dispatch:

permissions:
  contents: write

jobs:
  build:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 8.0.x

      - run: dotnet restore __NAME__.csproj
      - run: dotnet build __NAME__.csproj --configuration Release --no-restore

      - name: Publish
        run: >
          dotnet publish __NAME__.csproj
          --configuration Release --runtime win-x64 --self-contained true
          -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
          --output publish

      - uses: actions/upload-artifact@v4
        with:
          name: __NAME__-win-x64
          path: publish

      - name: Zip (tags only)
        if: startsWith(github.ref, 'refs/tags/v')
        shell: pwsh
        run: Compress-Archive -Path publish/* -DestinationPath __NAME__-win-x64.zip

      - name: Release (tags only)
        if: startsWith(github.ref, 'refs/tags/v')
        uses: softprops/action-gh-release@v2
        with:
          files: __NAME__-win-x64.zip
""";
}
