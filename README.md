# SliderLapping

Windows desktop app (WPF + BAT) para sa Slider Lapping. Ang C# app ang screens at settings; ang BAT ang tuloy-tuloy na trabaho (pagbasa ng folder, pagkopya, sync) para hindi mag-freeze ang app.

- **UI:** WPF (MVVM)
- **Target:** .NET Framework 4.8 (kasama na sa Windows 10/11, walang kailangang i-install)
- **Tumatakbo bilang:** normal user (walang admin)
- **Version:** nasa `Directory.Build.props`

## Paano i-build
1. Buksan ang `SliderLapping.sln` sa Visual Studio.
2. Build > Configuration: Release.
3. Ipamahagi ang BUONG laman ng `src\SliderLapping.App.Wpf\bin\Release\net48\` (naka-zip).

## Settings (T01)
Nasa `%LocalAppData%\SliderLapping\settings.ini` (kada user; ginagawa ng app, hindi ie-edit ng user). Kailangang kumpleto at valid ang 6 na folder bago gumana ang app.

| Key | Para saan | Kailangan |
|---|---|---|
| `schema_version` | Bersyon ng format (ngayon: 1) | - |
| `server_path` | Server folder | masusulatan |
| `saving_path` | Saving folder | masusulatan |
| `send_to_path` | Send-to folder | masusulatan |
| `data_source_1_path`, `data_source_2_path`, `data_source_3_path` | Data sources | basa lang |

Format: `key=value`, isang linya kada key, UTF-8 na walang BOM, CRLF. Ito rin ang babasahin ng BAT.

---

# OVERVIEW

Mapa ng project. Dagdag lang ang pagbabago; ang luma ay minamarkahang `[LUMA]` o `[BINURA v#]`.
Huling update: v1 (T00, 2026-12-01).

## A. FILES

| File | Responsibilidad |
|---|---|
| `Directory.Build.props` | Version at shared na setting ng lahat ng project |
| `.editorconfig`, `.gitattributes`, `.gitignore` | Style, line endings (CRLF), at ignore rules |
| `README.md`, `CHANGELOG.md` | Overview/mapa at talaan ng pagbabago |
| `src/SliderLapping.Core/Time/IClock.cs` | Kontrata ng kasalukuyang oras |
| `src/SliderLapping.Core/Logging/LogLevel.cs` | Bigat ng log entry |
| `src/SliderLapping.Core/Logging/IAppLogger.cs` | Kontrata ng logger |
| `src/SliderLapping.Core/Logging/AppLoggerExtensions.cs` | Info, Warning, Error na maiikling tawag |
| `src/SliderLapping.Infrastructure/Time/SystemClock.cs` | Totoong orasan |
| `src/SliderLapping.Infrastructure/Logging/LoggingConstants.cs` | Constants ng logging |
| `src/SliderLapping.Infrastructure/Logging/FileAppLogger.cs` | Nagsusulat ng log file, retention |
| `src/SliderLapping.Infrastructure/Logging/LogDirectoryResolver.cs` | Pumipili ng masusulatang folder ng logs |
| `src/SliderLapping.Presentation/` | ViewModels at Commands (walang laman pa; T03) |
| `src/SliderLapping.App.Wpf/App.xaml`, `App.xaml.cs` | Startup at composition root |
| `src/SliderLapping.App.Wpf/AppConstants.cs` | Constants ng app |
| `src/SliderLapping.App.Wpf/app.manifest` | asInvoker, PerMonitorV2 DPI |
| `src/SliderLapping.App.Wpf/Resources/AppMessages.cs` | Lahat ng text sa user |
| `src/SliderLapping.App.Wpf/Startup/SingleInstanceGuard.cs` | Isang instance lang |
| `src/SliderLapping.App.Wpf/Startup/GlobalExceptionHandler.cs` | Global na tagasalo ng error |
| `src/SliderLapping.App.Wpf/Views/MainWindow.xaml(.cs)` | Placeholder na unang window |
| `tests/SliderLapping.Tests/Support/FakeClock.cs` | Fake na orasan para sa tests |
| `tests/SliderLapping.Tests/Support/TemporaryDirectory.cs` | Pansamantalang folder sa tests |
| `tests/SliderLapping.Tests/Logging/FileAppLoggerTests.cs` | Tests ng FileAppLogger |
| `tests/SliderLapping.Tests/Logging/LogDirectoryResolverTests.cs` | Tests ng LogDirectoryResolver |

## B. CLASSES

| Pangalan | File | Ginagawa | Used by | Uses |
|---|---|---|---|---|
| `IClock` | IClock.cs | Kontrata ng kasalukuyang oras | FileAppLogger | - |
| `SystemClock` | SystemClock.cs | Totoong oras ng PC | App | System.DateTime |
| `LogLevel` (enum) | LogLevel.cs | Info, Warning, Error | IAppLogger, AppLoggerExtensions, FileAppLogger | - |
| `IAppLogger` | IAppLogger.cs | Kontrata ng logger | AppLoggerExtensions, GlobalExceptionHandler, App | LogLevel |
| `AppLoggerExtensions` | AppLoggerExtensions.cs | Maiikling tawag sa logger | App, GlobalExceptionHandler | IAppLogger |
| `FileAppLogger` | FileAppLogger.cs | Sulat sa log file, retention | App, FileAppLoggerTests | IClock, LoggingConstants |
| `LoggingConstants` | LoggingConstants.cs | Constants ng logging | FileAppLogger, LogDirectoryResolver, App | - |
| `LogDirectoryResolver` | LogDirectoryResolver.cs | Pumipili ng folder ng logs | App, LogDirectoryResolverTests | LoggingConstants |
| `App` | App.xaml.cs | Startup, composition root | WPF runtime | SingleInstanceGuard, GlobalExceptionHandler, FileAppLogger, LogDirectoryResolver, SystemClock, MainWindow |
| `AppConstants` | AppConstants.cs | Constants ng app | App | - |
| `AppMessages` | AppMessages.cs | Text sa user | App, GlobalExceptionHandler, MainWindow.xaml | - |
| `SingleInstanceGuard` | SingleInstanceGuard.cs | Named mutex | App | System.Threading.Mutex |
| `GlobalExceptionHandler` | GlobalExceptionHandler.cs | Sumasalo ng error, log, friendly na mensahe | App | IAppLogger, AppMessages |
| `MainWindow` | MainWindow.xaml(.cs) | Placeholder na window | App | - |
| `FakeClock` | FakeClock.cs | Fake IClock | FileAppLoggerTests | IClock |
| `TemporaryDirectory` | TemporaryDirectory.cs | Pansamantalang folder | Tests | System.IO |
| `FileAppLoggerTests` | FileAppLoggerTests.cs | Tests ng logger | test runner | FileAppLogger, FakeClock, TemporaryDirectory |
| `LogDirectoryResolverTests` | LogDirectoryResolverTests.cs | Tests ng resolver | test runner | LogDirectoryResolver, TemporaryDirectory |

## C. METHODS

| Pangalan(parameters) | File | Input -> Output | Ginagawa | Called by | Calls | Error handling |
|---|---|---|---|---|---|---|
| `IAppLogger.Log(level, message, exception)` | IAppLogger.cs | LogLevel, string, Exception -> void | Sumusulat ng entry | AppLoggerExtensions | (implementasyon) | - |
| `AppLoggerExtensions.Info(logger, message)` | AppLoggerExtensions.cs | string -> void | Log na Info | App.OnStartup | IAppLogger.Log | - |
| `AppLoggerExtensions.Warning(logger, message)` | AppLoggerExtensions.cs | string -> void | Log na Warning | (susunod na tasks) | IAppLogger.Log | - |
| `AppLoggerExtensions.Error(logger, message, exception)` | AppLoggerExtensions.cs | string, Exception -> void | Log na Error | GlobalExceptionHandler | IAppLogger.Log | - |
| `FileAppLogger(logDirectory, clock, retentionDays)` | FileAppLogger.cs | string, IClock, int -> instance | Gumagawa ng logger, nagbubura ng lumang log | App.TryCreateLogger | DeleteExpiredFiles | ArgumentException, ArgumentNullException, ArgumentOutOfRangeException sa maling input |
| `FileAppLogger.Log(level, message, exception)` | FileAppLogger.cs | LogLevel, string, Exception -> void | Nagsusulat sa araw-araw na file | AppLoggerExtensions | BuildFileName, FormatEntry, RecordFailure | IOException at UnauthorizedAccessException ay nahuhuli at napupunta sa LastWriteError |
| `LogDirectoryResolver.Resolve(baseDirectory, applicationName)` | LogDirectoryResolver.cs | string, string -> string | Hinahanap ang masusulatang logs folder | App.TryCreateLogger | IsWritable | Nagtatapon ng IOException o UnauthorizedAccessException kung walang magawang folder |
| `SingleInstanceGuard(mutexName)` | SingleInstanceGuard.cs | string -> instance | Kumukuha ng mutex | App.OnStartup | Mutex | - |
| `SingleInstanceGuard.Dispose()` | SingleInstanceGuard.cs | - -> void | Naglalabas ng mutex | App.OnExit | Mutex.ReleaseMutex | - |
| `GlobalExceptionHandler(logger)` | GlobalExceptionHandler.cs | IAppLogger -> instance | Gumagawa ng handler | App.OnStartup | - | ArgumentNullException kung null |
| `GlobalExceptionHandler.Register(application)` | GlobalExceptionHandler.cs | Application -> void | Nagkakabit ng 3 global na handler | App.OnStartup | - | - |
| `App.OnStartup(e)` | App.xaml.cs | StartupEventArgs -> void | Startup ng app | WPF runtime | SingleInstanceGuard, TryCreateLogger, Register, MainWindow.Show | Friendly na message box; Shutdown kung hindi makapagsimula |
| `App.OnExit(e)` | App.xaml.cs | ExitEventArgs -> void | Binibitawan ang mutex | WPF runtime | SingleInstanceGuard.Dispose | - |
| `MainWindow()` | MainWindow.xaml.cs | - -> instance | Naglo-load ng XAML | App.OnStartup | InitializeComponent | - |

Private (para sa mapa): `FileAppLogger.BuildFileName`, `FormatEntry`, `DeleteExpiredFiles`, `TryReadFileDate`, `RecordFailure`; `LogDirectoryResolver.IsWritable`; `App.TryCreateLogger`; `GlobalExceptionHandler.OnDispatcherUnhandledException`, `OnDomainUnhandledException`, `OnUnobservedTaskException`, `ShowFriendlyMessage`.

## D. VARIABLES / CONSTANTS

| Pangalan | File | Type | Halaga | Para saan | Ginagamit sa |
|---|---|---|---|---|---|
| `LoggingConstants.FileNamePrefix` | LoggingConstants.cs | const string | `SliderLapping_` | Simula ng pangalan ng log file | FileAppLogger |
| `LoggingConstants.FileExtension` | LoggingConstants.cs | const string | `.log` | Extension ng log file | FileAppLogger |
| `LoggingConstants.FileDateFormat` | LoggingConstants.cs | const string | `yyyy-MM-dd` | Petsa sa pangalan ng file | FileAppLogger |
| `LoggingConstants.TimestampFormat` | LoggingConstants.cs | const string | `yyyy-MM-dd HH:mm:ss` | Oras sa loob ng linya | FileAppLogger.FormatEntry |
| `LoggingConstants.LogFolderName` | LoggingConstants.cs | const string | `logs` | Pangalan ng folder ng logs | LogDirectoryResolver |
| `LoggingConstants.ProbeFilePrefix` | LoggingConstants.cs | const string | `.write-test-` | Test file ng pagsubok kung masusulatan | LogDirectoryResolver.IsWritable |
| `LoggingConstants.DefaultRetentionDays` | LoggingConstants.cs | const int | `30` | Ilang araw itatago ang log | App.TryCreateLogger |
| `AppConstants.ApplicationName` | AppConstants.cs | const string | `SliderLapping` | Pangalan ng fallback log folder | App.TryCreateLogger |
| `AppConstants.SingleInstanceMutexName` | AppConstants.cs | const string | `Local\SliderLapping.SingleInstance` | Single instance | App.OnStartup |
| `AppMessages.AppTitle` | AppMessages.cs | const string | `Slider Lapping` | Pamagat ng window at message box | MainWindow.xaml, App, GlobalExceptionHandler |
| `AppMessages.AlreadyRunningText` | AppMessages.cs | const string | (tingnan ang file) | Mensahe kapag bukas na ang app | App.OnStartup |
| `AppMessages.UnhandledErrorText` | AppMessages.cs | const string | (tingnan ang file) | Friendly na error | GlobalExceptionHandler |
| `AppMessages.LogFolderUnavailableText` | AppMessages.cs | const string | (tingnan ang file) | Walang masulatang log folder | App.TryCreateLogger |
| `AppMessages.PlaceholderText` | AppMessages.cs | const string | (tingnan ang file) | Text ng placeholder window | MainWindow.xaml |
| `FileAppLogger.LastWriteError` | FileAppLogger.cs | string (property) | null o mensahe | Pinakahuling error sa pagsulat | FileAppLoggerTests, (susunod na UI) |
| `IClock.Now` | IClock.cs | DateTime (property) | oras | Kasalukuyang oras | FileAppLogger |
| `SingleInstanceGuard.IsFirstInstance` | SingleInstanceGuard.cs | bool (property) | true/false | Kung unang instance | App.OnStartup |

## E. EVENTS / COMMANDS

| Event o Command | View | Handler | Ginagawa |
|---|---|---|---|
| `Application.DispatcherUnhandledException` | (global) | `GlobalExceptionHandler.OnDispatcherUnhandledException` | Log, friendly na mensahe, tuloy ang app |
| `AppDomain.UnhandledException` | (global) | `GlobalExceptionHandler.OnDomainUnhandledException` | Log, friendly na mensahe |
| `TaskScheduler.UnobservedTaskException` | (global) | `GlobalExceptionHandler.OnUnobservedTaskException` | Log, SetObserved |

Wala pang Commands ng ViewModel (T03).

## F. BAT FILES

Wala pa. Ang `scripts\bat\` ay gagawin sa T04. Kinokopya ang mga ito sa output ng `App.Wpf.csproj` (Content Include).

## G. SETTINGS KEYS / FILES

| Key o file | Laman | Para saan | Nagbabasa o nagsusulat |
|---|---|---|---|
| `logs\SliderLapping_yyyy-MM-dd.log` (sa tabi ng exe, o `%LocalAppData%\SliderLapping\logs`) | Log entries | Pagsubaybay at pag-debug | `FileAppLogger` (sulat) |
| `settings.ini` | (T01) 6 na path | Config ng app at ng BAT | (T01) |

## H. DEPENDENCY MAP

- App.Wpf -> Presentation -> Core
- App.Wpf -> Infrastructure (composition root lang) -> Core
- Infrastructure -> Core
- Tests -> Core, Infrastructure
- App.Wpf -> scripts\bat\*.bat (T04; kinokopya sa output)

---

# KNOWN ISSUES / TODO

- 2026-12-01: Hindi pa napatunayan ang build at tests sa totoong PC (T00 ay ginawa nang walang dotnet sa environment). I-build at i-test sa PC.
- 2026-12-01: Placeholder lang ang `MainWindow`; papalitan sa T03 (Settings screen) at T05 (shell).
- 2026-12-01: Walang Theme pa (Light/Dark, tokens); T02.
- 2026-12-01: Walang laman pa ang `SliderLapping.Presentation`; T03.
