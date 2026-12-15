// ===================================================================
//  App.cs
//  Merged from the files listed below. Originals are kept in:
//  _backups\20261025-0326-before-merge\source
//    - AssemblyInfo.cs
//    - AppInfo.cs
//
//  This project has no namespaces, so concatenating the type
//  declarations of several files into one compilation unit is
//  behaviour-preserving. Only the using directives had to be
//  hoisted to the top of the file as a union.
// ===================================================================

using System;
using System.Reflection;


// ---------------- from AssemblyInfo.cs ----------------
[assembly: AssemblyTitle("今日清单")]
[assembly: AssemblyDescription("低占用玻璃桌面清单 · 日期、子任务与模板导入")]
[assembly: AssemblyVersion("5.14.0.0")]
[assembly: AssemblyFileVersion("5.14.0.0")]

// ---------------- from AppInfo.cs ----------------
// Single source of truth for the program name and version.
// build.ps1 regenerates BuildStamp.cs (which declares AppInfo.BuildStamp) on every
// build, so the window, the templates and every exported document report the same
// version instead of four hand-edited literals drifting apart.
public static partial class AppInfo {
    public const string Name = "今日清单";
    public const string Version = "5.14";
    public const string Display = Name + " " + Version;
}
