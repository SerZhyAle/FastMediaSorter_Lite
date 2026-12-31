; Fast Media Sorter & Sharing for Windows - Inno Setup script
; Built by CI; invoke with:
;   ISCC.exe /DVersion=<x.y.z.w> /DSourceDir=<staged-tree> /O<output-dir> FastMediaSorter.iss

#ifndef Version
  #define Version "0.0.0.0"
#endif

#ifndef SourceDir
  #error SourceDir must be defined (path to the staged build output)
#endif

; The wording of the offline support payloads (VLC codecs, PDFium, OCR models), shared with the
; Server setup so the two describe the same payload the same way (L0307). The packagers pass
; /DNoOcrModels when the PAIR was built without OCR models and /DOcrBest when the best models are
; bundled too (scripts\lib\InstallerPayloadSelection.ps1 derives both from the stage's payload manifest).
#include "OfflineSupportText.isi"

#if !DirExists(AddBackslash(SourceDir) + "dotnet\host\fxr") || !DirExists(AddBackslash(SourceDir) + "dotnet\shared\Microsoft.NETCore.App") || !DirExists(AddBackslash(SourceDir) + "dotnet\shared\Microsoft.WindowsDesktop.App")
  #error The shared .NET 10 runtime (dotnet\) is missing from the stage; rebuild the stage before compiling Setup.
#endif
#if !FileExists(AddBackslash(SourceDir) + "app\FastMediaSorter_LITE.dll") || !FileExists(AddBackslash(SourceDir) + "app\FastMediaSorterCompanion.dll")
  #error The shared-runtime managed app\ assemblies are missing from the stage; rebuild the stage before compiling Setup.
#endif

; Display name shown throughout the wizard screens, Start-menu shortcuts and the
; setup.exe file properties. The channel/identity name below is kept separate on
; purpose (docs/guides/PRODUCT_NAMING.md owns the names and section 2 the frozen anchors).
#define AppName       "Fast Media Sorter & Sharing for Windows"
; The same name for a WIZARD LABEL or a checkbox: Inno reads a single "&" there as a
; mnemonic prefix and would underline the next letter, so it is doubled. The [Setup]
; directives, the window titles, the message-box texts, the shortcut names and the
; registry text take the plain AppName. (docs/guides/PRODUCT_NAMING.md rule 1.)
#define AppNameLabel  StringChange(AppName, "&", "&&")
; The Share Manager's shortcut name: component first, product as suffix, the same
; pattern as the program's window title. It is a FILE name (a .lnk), so it must not
; carry the colon the Server edition's wizard name has (see FastMediaSorterServer.iss);
; an ampersand is a legal file-name character and the Start menu shows it as it is.
#define ShareManagerName "Share Manager - Fast Media Sorter & Sharing"
; The exchange server's name (docs/guides/PRODUCT_NAMING.md section 1; src/ProductNames.vb
; ExchangeServer). Never shortened (the short form reads as Microsoft's product), not translated,
; Latin in every setup language. A wizard label needs a doubled ampersand only for a name that
; carries one - this name has none, so the plain define serves.
#define ExchangeServerName "Media Exchange Server"
; THE SHIPPING GATE of the exchange component (specification 133 section 8, ticket 141): the
; packagers pass /DNoExchange unless -IncludeExchange / INCLUDE_EXCHANGE opened the gate, and the
; component, its [Files], messages and uninstall code then compile out (#ifndef NoExchange).
; The "exchange\*" Exclude of the `core` wildcard below stays ALWAYS - it is not governed by the
; gate (R3 trap 1: without it the unchecked component would be written by the wildcard).
; FROZEN identity name for the "Add/Remove Programs" (ARP) entry. winget and the
; Store correlate the installed app to their manifests by this ARP DisplayName,
; so it must stay "FastMediaSorter LITE" even though the wizard now shows the new
; display name. Pinned via UninstallDisplayName below - NEVER change it.
#define AppNameArp    "FastMediaSorter LITE"
#define AppPublisher  "SerZhyAle"
; The viewer ships as TWO exes in one folder (CLAUDE.md "Project identity"):
;   AppExeName    - the .NET 10 x64 mainline. FROZEN name: it replaces the exe of
;                   an existing installation in place. Needs Windows 10 1607+.
;   AppExeNameX86 - the lean net48 32-bit sibling, for Windows 7/8.1 where the
;                   mainline's runtime cannot run at all.
; Shortcuts, the post-install launch and the file associations are wired to
; whichever of the two can actually run on THIS machine - see UseModernExe below.
#define AppExeName    "FastMediaSorter_LITE.exe"
#define AppExeNameX86 "FastMediaSorter_x86.exe"
#define AppURL        "https://github.com/SerZhyAle/FastMediaSorter_Lite"

[Setup]
AppId={{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}
AppName={#AppName}
AppVersion={#Version}
AppVerName={#AppName} {#Version}
; Pin the ARP DisplayName to the frozen channel name (byte-identical to the value
; AppVerName produced before this rename) so winget-upgrade correlation and the
; Store listing stay intact while every wizard screen shows the new display name.
UninstallDisplayName={#AppNameArp} {#Version}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\FastMediaSorter_LITE
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; The group page is off, so there is no user choice to remember - and Inno's default of
; reusing the name a previous install recorded turns DefaultGroupName into a fallback
; nobody reaches. That is what kept the Server edition out of this shared folder for a
; release (see FastMediaSorterServer.iss); here it is a latent trap of the same shape,
; armed the next time the display name moves. The [InstallDelete] of the pre-rename
; folder below stays as it is - this makes it belt and braces rather than the only line
; of defence.
UsePreviousGroup=no
LicenseFile={#SourceDir}\LICENSE
OutputBaseFilename=FastMediaSorter-{#Version}-windows-x64-setup
; This .iss lives at <repo>\publishing\installer, so the repo-root assets tree is two levels up.
SetupIconFile=..\..\assets\icons\Fast_Media_Sorter.ico
UninstallDisplayIcon={app}\{#AppExeName}
; Published artifacts use max ratio (lzma2/ultra). Local convenience builds can
; pass /DFastCompression for a much faster compile at the cost of a larger file -
; only the compression setting changes, every install-identity anchor is untouched.
#ifdef FastCompression
Compression=lzma2/fast
SolidCompression=no
#else
Compression=lzma2/ultra
SolidCompression=yes
#endif
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
; Installing/uninstalling is at minimum a version replacement - an already-running
; viewer instance must not be left holding the old exe open. Setup/Uninstall detect it
; via this single-instance mutex (Main_Form.vb) and close it gracefully before
; touching files. The tray-resident Companion app AND its worker are invisible to
; this mutex (and cannot be closed by the Restart Manager - the Companion autostarts
; to the tray and never exits on a window-close); StopCompanionWorker in [Code]
; terminates both of those explicitly.
; Silent updates must not abort on the viewer mutex before PrepareToInstall runs:
; stop-companion.ps1 closes an idle viewer gently (WM_CLOSE) and replaceable files carry
; restartreplace for a file some other program holds. A viewer that stays open ends a silent
; Setup before any file is changed (FMSWIN-1594).
RestartApplications=no
ChangesAssociations=yes
MinVersion=6.1
VersionInfoVersion={#Version}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#Version}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

; Setup type + component labels (see [Types]/[Components]). The wizard appends each
; component's on-disk size after the text automatically, so the package weight is
; shown per part - the "what & why" is the description itself.
[CustomMessages]
english.ViewerStillOpen=Fast Media Sorter is open and busy. Close it, then start the update again. Nothing was changed.
russian.ViewerStillOpen=Fast Media Sorter открыт и занят. Закройте его и запустите обновление ещё раз. Ничего не изменено.
ukrainian.ViewerStillOpen=Fast Media Sorter відкрито й він зайнятий. Закрийте його й запустіть оновлення ще раз. Нічого не змінено.
english.OpenFileDoCommander=Explore FileDO Commander, a two-panel file manager
russian.OpenFileDoCommander=Открыть страницу двухпанельного файлового менеджера FileDO Commander
ukrainian.OpenFileDoCommander=Відкрити сторінку двопанельного файлового менеджера FileDO Commander
english.InstallWallpaper=Enable animated desktop wallpaper (runs at sign-in; tray icon lets you pause, tune or stop it)
russian.InstallWallpaper=Включить анимированные обои рабочего стола (запускаются при входе в систему; значок в трее позволяет поставить на паузу, настроить или выключить их)
ukrainian.InstallWallpaper=Увімкнути анімовані шпалери робочого столу (запускаються під час входу в систему; значок у треї дозволяє поставити на паузу, налаштувати або вимкнути їх)
english.CompFileDO=FileDO tool and virtual disk host - always installed (disk sharing stays off until you enable it)
russian.CompFileDO=Инструмент и хост виртуальных дисков FileDO - ставится всегда (общий доступ к дискам включается отдельно)
ukrainian.CompFileDO=Інструмент і хост віртуальних дисків FileDO - ставиться завжди (спільний доступ до дисків вмикається окремо)
#ifndef NoExchange
english.CompExchange={#ExchangeServerName} - optional extra: a server you run yourself, through which your devices reach each other (not installed unless ticked; nothing runs and no firewall rule exists until you ask for it in the Share Manager)
russian.CompExchange={#ExchangeServerName} - необязательное дополнение: сервер, который вы запускаете сами и через который ваши устройства связываются друг с другом (не ставится, пока вы его не отметите; ничего не запускается и правило брандмауэра не добавляется, пока вы сами не попросите об этом в Менеджере общего доступа)
ukrainian.CompExchange={#ExchangeServerName} - необов’язкове доповнення: сервер, який ви запускаєте самі і через який ваші пристрої зв’язуються між собою (не ставиться, доки ви його не позначите; нічого не запускається, а правило брандмауера не додається, доки ви самі не попросите про це в Менеджері спільного доступу)
#endif
english.TypeFull=Full - everything offline-ready (recommended)
english.TypeCompact=Compact - the media and file manager without folder sharing (codecs & models download on demand)
english.TypeCustom=Custom
english.CompCore=Core - media and file manager (required)
english.CompCodecs=Video codecs (VLC) - offline playback of AVI, MKV, VP9 and other formats
english.CompPdf=PDF preview (PDFium, 5 MB) - pages and OCR inside the media and file manager
english.CompOcr=OCR & translation models - offline on-image text recognition
english.CompShare=Local sharing service (Share Manager + SFTP worker) - optional; shares folders over SFTP and joins this PC to an exchange account; sharing is off until you enable it (shares the bundled .NET runtime); scheduled file operations are the separate item below
english.CompScheduled=Scheduled file operations - installed together with the Share Manager (the same component payload, no extra download); run by the Share Manager in your signed-in session or by its optional Windows service, managed from its settings
english.ShareManagerComment=Share folders from this PC to an Android phone over Wi-Fi
english.ShareDesktopIcon=Create a desktop shortcut for the Share Manager

russian.TypeFull=Полная - всё для работы без интернета (рекомендуется)
russian.TypeCompact=Компактная - медиа- и файловый менеджер без раздачи папок (кодеки и модели скачаются по мере надобности)
russian.TypeCustom=Выборочная
russian.CompCore=Ядро - медиа- и файловый менеджер (обязательно)
russian.CompCodecs=Видео-кодеки (VLC) - оффлайн-воспроизведение AVI, MKV, VP9 и других форматов
russian.CompPdf=Просмотр PDF (PDFium, 5 МБ) - страницы и OCR в медиа- и файловом менеджере
russian.CompOcr=Модели OCR и перевода - распознавание текста на изображении без интернета
russian.CompShare=Локальная служба раздачи (Менеджер общего доступа + SFTP-воркер) - необязательно; раздаёт папки по SFTP и подключает этот ПК к учётной записи обмена; раздача выключена, пока вы её не включите (использует общий встроенный рантайм .NET); файловые операции по расписанию - отдельный пункт ниже
russian.CompScheduled=Файловые операции по расписанию - устанавливаются вместе с менеджером общего доступа (тот же компонент, без отдельной загрузки); выполняются менеджером в вашем сеансе или его необязательной службой Windows, управляются в его настройках
russian.ShareManagerComment=Раздача папок этого ПК на телефон Android по Wi-Fi
russian.ShareDesktopIcon=Создать ярлык Менеджера общего доступа на рабочем столе

ukrainian.TypeFull=Повна - усе для роботи без інтернету (рекомендовано)
ukrainian.TypeCompact=Компактна - медіа- та файловий менеджер без роздачі тек (кодеки та моделі завантажаться за потреби)
ukrainian.TypeCustom=Вибіркова
ukrainian.CompCore=Ядро - медіа- та файловий менеджер (обов'язково)
ukrainian.CompCodecs=Відео-кодеки (VLC) - офлайн-відтворення AVI, MKV, VP9 та інших форматів
ukrainian.CompPdf=Перегляд PDF (PDFium, 5 МБ) - сторінки та OCR у медіа- та файловому менеджері
ukrainian.CompOcr=Моделі OCR та перекладу - розпізнавання тексту на зображенні без інтернету
ukrainian.CompShare=Локальна служба роздачі (Менеджер спільного доступу + SFTP-воркер) - необов’язково; роздає теки по SFTP і підключає цей ПК до облікового запису обміну; роздача вимкнена, доки ви її не ввімкнете (використовує спільний вбудований рантайм .NET); файлові операції за розкладом - окремий пункт нижче
ukrainian.CompScheduled=Файлові операції за розкладом - встановлюються разом із менеджером спільного доступу (той самий компонент, без окремого завантаження); виконуються менеджером у вашому сеансі або його необов'язковою службою Windows, керуються в його налаштуваннях
ukrainian.ShareManagerComment=Роздача тек цього ПК на телефон Android через Wi-Fi
ukrainian.ShareDesktopIcon=Створити ярлик Менеджера спільного доступу на робочому столі

; Prepend an honest one-liner to the component-selection page: the viewer is light,
; the weight is optional offline payload the user can trim.
[Messages]
english.SelectComponentsLabel2=This is one program with a few roles. The media and file manager is required, and the FileDO tool is always installed. The local sharing service and scheduled file operations (two separate items), {#SupportListEn} are optional, and sharing stays off until you enable it - keep everything for full offline use, or clear what you don't need ({#SupportLaterEn}).{#SupportNoteEn} Click Next when you are ready to continue.
russian.SelectComponentsLabel2=Это одна программа с несколькими ролями. Обязательная часть - медиа- и файловый менеджер, а инструмент FileDO ставится всегда. Локальная служба раздачи и файловые операции по расписанию (два отдельных пункта), {#SupportListRu} необязательны, а общий доступ остаётся выключенным, пока вы его не включите: оставьте всё для полной работы без интернета или снимите ненужное ({#SupportLaterRu}).{#SupportNoteRu} Нажмите "Далее", когда будете готовы продолжить.
ukrainian.SelectComponentsLabel2=Це одна програма з кількома ролями. Обов'язкова частина - медіа- та файловий менеджер, а інструмент FileDO ставиться завжди. Локальна служба роздачі та файлові операції за розкладом (два окремі пункти), {#SupportListUk} необов’язкові, а спільний доступ лишається вимкненим, доки ви його не ввімкнете: залиште все для повної роботи без інтернету або зніміть непотрібне ({#SupportLaterUk}).{#SupportNoteUk} Натисніть "Далі", коли будете готові продовжити.

; Explain the admin choice at the exact spot it is made (the built-in "Select Setup
; Install Mode" screen shown by PrivilegesRequiredOverridesAllowed=dialog), so the user
; can weigh it and decide before any UAC prompt. Both modes now install the SAME
; feature set - the optional components stopped being admin-only (see the comment above
; the optional [Files] entries); administrator rights buy exactly one thing here, the
; ability to switch folder sharing on during setup, because that writes a Windows
; Firewall rule. %1 = application name, %n = line break. Text1 is shown when "all users"
; is the default and Text2 when "you only" is (our default is lowest -> Text2), so both
; carry the same explanation.
english.PrivilegesRequiredOverrideText1=%1 can be installed for all users of this computer (requires administrator rights) or for you only (no administrator rights).%n%nBoth modes install the same features, including the Android folder-sharing companion, {#SupportOfflineEn}. Folder sharing can be switched on in either mode - Windows asks for approval once for its firewall rule. The real difference is only where the program lands and whether the other accounts on this PC see it.
english.PrivilegesRequiredOverrideText2=%1 can be installed for you only (no administrator rights) or for all users of this computer (requires administrator rights).%n%nBoth modes install the same features, including the Android folder-sharing companion, {#SupportOfflineEn}. Folder sharing can be switched on in either mode - Windows asks for approval once for its firewall rule. The real difference is only where the program lands and whether the other accounts on this PC see it.
russian.PrivilegesRequiredOverrideText1=%1 можно установить для всех пользователей этого компьютера (нужны права администратора) или только для вас (без прав администратора).%n%nОба режима ставят одинаковый набор возможностей, включая компаньон для раздачи папок на Android, {#SupportOfflineRu}. Раздачу папок можно включить в любом из них - Windows один раз попросит подтверждение для правила брандмауэра. Разница только в том, куда попадёт программа и увидят ли её другие учётные записи этого ПК.
russian.PrivilegesRequiredOverrideText2=%1 можно установить только для вас (без прав администратора) или для всех пользователей этого компьютера (нужны права администратора).%n%nОба режима ставят одинаковый набор возможностей, включая компаньон для раздачи папок на Android, {#SupportOfflineRu}. Раздачу папок можно включить в любом из них - Windows один раз попросит подтверждение для правила брандмауэра. Разница только в том, куда попадёт программа и увидят ли её другие учётные записи этого ПК.
ukrainian.PrivilegesRequiredOverrideText1=%1 можна встановити для всіх користувачів цього комп'ютера (потрібні права адміністратора) або лише для вас (без прав адміністратора).%n%nОбидва режими встановлюють однаковий набір можливостей, включно з компаньйоном для роздачі тек на Android, {#SupportOfflineUk}. Роздачу тек можна ввімкнути в будь-якому з них - Windows один раз попросить підтвердження для правила брандмауера. Різниця лише в тому, куди потрапить програма й чи побачать її інші облікові записи цього ПК.
ukrainian.PrivilegesRequiredOverrideText2=%1 можна встановити лише для вас (без прав адміністратора) або для всіх користувачів цього комп'ютера (потрібні права адміністратора).%n%nОбидва режими встановлюють однаковий набір можливостей, включно з компаньйоном для роздачі тек на Android, {#SupportOfflineUk}. Роздачу тек можна ввімкнути в будь-якому з них - Windows один раз попросить підтвердження для правила брандмауера. Різниця лише в тому, куди потрапить програма й чи побачать її інші облікові записи цього ПК.

[Tasks]
; Only offered with the share component: here the viewer is the product and the Share
; Manager the side tool. Nothing else puts the manager on screen - it has no file
; association and its own tray icon only exists once something has started it.
Name: "sharedesktopicon"; Description: "{cm:ShareDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Components: share scheduled; Flags: unchecked

; The viewer itself is tiny; almost all of the package weight is optional,
; offline-ready payload (VLC codecs, OCR models, the Share companion). Exposing it
; as selectable components lets the wizard show each part's size + purpose and lets
; the user leave out what they do not need (those parts then download on demand, or
; the feature is simply absent). Silent installs (winget / Store) pick the first
; type = "full", so unattended flows are unchanged.
[Types]
Name: "full";    Description: "{cm:TypeFull}"
Name: "compact"; Description: "{cm:TypeCompact}"
Name: "custom";  Description: "{cm:TypeCustom}"; Flags: iscustom

[Components]
Name: "core";   Description: "{cm:CompCore}";   Types: full compact custom; Flags: fixed
Name: "codecs"; Description: "{cm:CompCodecs}"; Types: full
Name: "pdf"; Description: "{cm:CompPdf}"; Types: full; MinVersion: 10.0.14393
#ifndef NoOcrModels
; The OCR models are an explicit choice of the PAIR (L0307): the packagers pass /DNoOcrModels when both
; setups were built without them (Build-Installer.ps1 -SkipOcr), the item then does not exist and the
; wizard text says the models download on first use. A build that carries models never lists them
; without the files: the [Files] lines below have no skipifsourcedoesntexist.
Name: "ocr";    Description: "{cm:CompOcr}";    Types: full
#endif
; Share is offered ONLY where it can actually run. The Share Manager companion is
; .NET 10 x64, so on Windows 7/8.1 - which the setup-wide MinVersion=6.1 still lets
; Setup run on - it cannot start at all, and installing it there would put a button in
; the viewer leading to an exe the machine refuses to launch.
; 10.0.14393 is the same floor as the UseModernExe function below (keep the two in
; step). It is spelled as MinVersion and NOT as "Check: UseModernExe" because Check is
; not among the parameters [Components] accepts - only Name/Description/Types/
; ExtraDiskSpaceRequired/Flags plus the common Languages/MinVersion/OnlyBelowVersion.
Name: "share";  Description: "{cm:CompShare}";  Types: full; MinVersion: 10.0.14393

; Scheduled file operations as their own selectable item (L0297 quiz decision): scheduling is a
; reason to install the product on its own, so it is offered by name - but it is NOT a second
; payload. Ticking either this or `share` installs the SAME Share Manager payload once; there is
; no separate scheduling package, no Windows service, and no extra download. The children below
; (FileDO, exchange) stay children of `share` only - they are sharing capabilities, not
; scheduling ones. Same floor as `share` (.NET 10 x64 companion).
Name: "scheduled"; Description: "{cm:CompScheduled}"; Types: full; MinVersion: 10.0.14393

; FileDO (FMSWIN-0975): always installed in every type, no box to clear - the program
; routes file operations through it. Fixed in all three types, so a silent winget install
; (which takes `full`) and an update over an install that had it cleared both gain it. It
; stays a child of `share` and keeps `{app}\filedo` so the locator's search list holds.
Name: "share\filedo"; Description: "{cm:CompFileDO}"; Types: full compact custom; Flags: fixed; MinVersion: 10.0.14393
#ifndef NoExchange
; The Media Exchange Server (specification 133, ticket 141): NO Types on purpose - a component with
; no Types starts unticked, even in `full`, which is the type a silent winget install takes. So the
; exchange tree reaches a machine only when someone ticks the box (or passes /COMPONENTS=..share\exchange).
; A CHILD of `share` (specification 251 T-1): the exchange server is started by the Share Manager, so a
; machine must never get the tree without it. Inno Setup itself keeps that true - ticking the child ticks
; the parent, and /COMPONENTS=core,share\exchange installs `share` too (checked with a trial setup).
; dontinheritcheck: ticking `share` does not tick this child. MinVersion
; 10.0.14393: the binary is windows/amd64 and the Share Manager that starts it is .NET 10 x64, the same
; floor as `share`. The Server edition is a different case: its `exchange` is a flat component beside
; `server`, which is already fixed there.
Name: "share\exchange"; Description: "{cm:CompExchange}"; Flags: dontinheritcheck; MinVersion: 10.0.14393
#endif

[Files]
; Core (always installed): BOTH viewer exes - the .NET 10 x64 mainline
; (FastMediaSorter_LITE.exe) and its lean net48 sibling (FastMediaSorter_x86.exe)
; for machines the mainline cannot run on - plus the native Tesseract/OCR engine.
; They are picked up by this one wildcard; the big optional subtrees below are
; excluded so an unchecked component is genuinely not written to disk. "exchange\*" is
; the exchange server's tree (specification 133): a local build deploys it into bin\Release
; for development, and nothing may install it from this wildcard - the optional `exchange`
; component (ticket 141, behind the shipping gate above) is its only way in.
; Exclude local runtime logs from hand compiles against a working directory too.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "libvlc\*,tessdata\*,tessdata-best\*,companion\*,filedo\*,exchange\*,dotnet\*,app\*,FastMediaSorterCompanion.exe,pdfium.dll,*.log,*.log.old"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: core
; Shared private .NET 10 runtime (FMSWIN-1526/1570): installed once for the 64-bit viewer and Share Manager.
Source: "{#SourceDir}\dotnet\*"; DestDir: "{app}\dotnet"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: core share scheduled; Check: UseModernExe
Source: "{#SourceDir}\app\*"; DestDir: "{app}\app"; Excludes: "FastMediaSorterCompanion.dll,FastMediaSorterCompanion.deps.json,FastMediaSorterCompanion.runtimeconfig.json"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: core; Check: UseModernExe
Source: "{#SourceDir}\pdfium.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace; Components: pdf; Check: UseModernExe
; The optional components below are NOT gated on an elevated install, and
; must not be gated on one again. They were (Check: OptionalPayloadAllowed =
; IsAdminInstallMode), and that silently reduced EVERY unattended install to the
; viewer alone: Inno runs in non administrative install mode whenever
; PrivilegesRequired=lowest and no /ALLUSERS was passed, which is exactly how
; winget invokes this setup (/VERYSILENT, no scope switch). The user downloaded a
; ~370 MB package and got none of its payload - no codecs, no OCR models, and no
; Share Manager at all, a feature that has no on-demand download path to recover
; through (the codecs and models at least self-heal via OptionalRuntimeManager).
; Nothing in these components needs admin: a per-user install writes them under
; %LocalAppData%\Programs like every other file. Administrator rights are still
; required for the ONE privileged step, the SFTP firewall rule, which remains an
; explicit opt-in - the installer checkbox (ShouldInstallServerFeatures below) or
; the deferred in-app opt-in via enable-share-server.ps1.
;
; Video codecs (LibVLC) - offline playback of AVI/MKV/VP9/etc. Absent = those
; formats fall back to on-demand runtime download (OptionalRuntimeManager).
; Whatever arch trees the staged payload holds are shipped as-is: the decision of
; which to carry lives in ONE place, Prepare-OcrOfflinePayload.ps1 (-KeepX86). By
; default it trims win-x86, so this x64 package ships win-x64 only and the x86
; viewer downloads its 32-bit codecs on first use.
; No skipifsourcedoesntexist (L0307): a setup that lists the item carries it, so a stage without
; libvlc\ fails the compile instead of producing a smaller, apparently complete installer.
Source: "{#SourceDir}\libvlc\*"; DestDir: "{app}\libvlc"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: codecs
#ifndef NoOcrModels
; OCR/translation language models: the fast set always, the best set when the pair was built with
; /DOcrBest. Both are required by the compile (no skipifsourcedoesntexist). Without models
; (/DNoOcrModels) the packs download on first OCR use instead of shipping in the installer.
Source: "{#SourceDir}\tessdata\*"; DestDir: "{app}\tessdata"; Flags: recursesubdirs createallsubdirs ignoreversion; Components: ocr
#ifdef OcrBest
Source: "{#SourceDir}\tessdata-best\*"; DestDir: "{app}\tessdata-best"; Flags: recursesubdirs createallsubdirs ignoreversion; Components: ocr
#endif
#endif
; Android Folder Share - the Share Manager launcher, its managed files in app\ (using the
; shared .NET 10 runtime in dotnet\), and its SFTP worker.
; No skipifsourcedoesntexist (L0307): the packagers stop on a stage without the Share Manager, and a
; setup that lists the item carries it.
Source: "{#SourceDir}\FastMediaSorterCompanion.exe"; DestDir: "{app}"; Flags: ignoreversion restartreplace; Components: share scheduled
Source: "{#SourceDir}\app\FastMediaSorterCompanion.dll"; DestDir: "{app}\app"; Flags: ignoreversion restartreplace; Components: share scheduled
Source: "{#SourceDir}\app\FastMediaSorterCompanion.deps.json"; DestDir: "{app}\app"; Flags: ignoreversion restartreplace; Components: share scheduled
Source: "{#SourceDir}\app\FastMediaSorterCompanion.runtimeconfig.json"; DestDir: "{app}\app"; Flags: ignoreversion restartreplace; Components: share scheduled
Source: "{#SourceDir}\companion\*"; DestDir: "{app}\companion"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: share scheduled
Source: "{#SourceDir}\filedo\*"; DestDir: "{app}\filedo"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: share\filedo
#ifndef NoExchange
; The Media Exchange Server tree: fms-exchange-server.exe, its .sha256, the firewall opt-in helper
; (enable-exchange-server.ps1) and README.txt. install-exchange-service.ps1 is the Server edition's
; service helper and is EXCLUDED here: a service is never created by a User install (133 6.1), and
; the Share Manager tells the editions apart by that file being present next to the exe.
; Deliberately WITHOUT skipifsourcedoesntexist: the packagers fail when the binary is missing, and
; a setup that claims the component must carry it. Nothing here runs by itself - no service, no
; rule, no port.
Source: "{#SourceDir}\exchange\*"; DestDir: "{app}\exchange"; Excludes: "install-exchange-service.ps1"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: share\exchange
#endif
; Helper Setup/Uninstall use to stop the running Companion app and its worker (see
; StopCompanionWorker in [Code]). Kept both as a dontcopy temp extract (Setup runs
; this before any app files exist yet, so it cannot read one from {app}) and as a
; normal installed file (Uninstall only has access to already-installed files).
Source: "stop-companion.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "stop-companion.ps1"; DestDir: "{app}"; Flags: ignoreversion
; Elevated helper for the deferred, in-app "enable server features" opt-in (adds /
; removes the SFTP firewall rule via one UAC prompt). Installed next to the exe so
; ServerFeatures.EnableViaElevation prefers it over a direct netsh fallback.
Source: "enable-share-server.ps1"; DestDir: "{app}"; Flags: ignoreversion; Components: share scheduled
; Elevated management helper for the in-app switch to always-on hosting: Share Manager
; -> "Manager settings.." -> Hosting -> switch to the Windows service. It is the SAME script the
; Server edition installer drives, so every machine-affecting step still lives in one
; auditable place; shipping it here is what lets an ordinary installation take that role
; on (behind one visible UAC prompt) instead of requiring a second download. It never
; runs by itself: nothing in this installer calls it during a normal install.
Source: "install-share-service.ps1"; DestDir: "{app}"; Flags: ignoreversion; Components: share scheduled

[InstallDelete]
; The Start-menu group has been renamed twice: "FastMediaSorter LITE" (the frozen
; Add/Remove Programs name), then "Fast Media Sorter for Windows", now the current
; AppName. DefaultGroupName follows AppName, so an upgrade creates a NEW folder and
; the old ones must go, or a user is left with two or three Start-menu folders. The
; install dir, exe, AppId and ARP name are unchanged, so these leftover shortcut
; folders are the only thing to clean.
Type: filesandordirs; Name: "{autoprograms}\FastMediaSorter LITE"
; The group of the previous release is removed ENTRY BY ENTRY and then, if nothing else
; is in it, as a folder - not outright. The Server edition used to share that group
; name, and a machine that has both editions and upgrades only this one must not lose
; the Server edition's shortcut; the Server installer clears its own entries from the
; old folder the next time it runs. Only the entries this installer created are named:
; the product shortcut, the Share Manager shortcut (old name) and the uninstall
; shortcut in each setup language (the leading space matches "<verb> <AppName>.lnk").
; The taskbar-pin care of the entry below applies here too: only the old group's
; copies go, the new group's shortcut of the same product is written back by [Icons]
; in this same run, and the exe path a pin resolves to has not moved.
Type: files; Name: "{autoprograms}\Fast Media Sorter for Windows\Fast Media Sorter for Windows.lnk"
Type: files; Name: "{autoprograms}\Fast Media Sorter for Windows\Fast Media Sorter - Share Manager.lnk"
Type: files; Name: "{autoprograms}\Fast Media Sorter for Windows\* Fast Media Sorter for Windows.lnk"
Type: dirifempty; Name: "{autoprograms}\Fast Media Sorter for Windows"
; The desktop shortcuts carry the product name too, and Inno never removes a shortcut a
; previous install created under a name this one no longer writes.
Type: files; Name: "{autodesktop}\Fast Media Sorter for Windows.lnk"
Type: files; Name: "{autodesktop}\Fast Media Sorter - Share Manager.lnk"

; The uninstall shortcut carries the name of the language the install ran in
; ("Uninstall .." / "Удалить .." / "Видалити .."), and Inno leaves the previous
; language's copy standing when that changes - so this machine had both an English and
; a Ukrainian one side by side. The leading space matches only the "<verb> <AppName>.lnk"
; forms, never "{#AppName}.lnk" itself, so the product's own shortcut is not deleted and
; recreated (which would break a taskbar pin resolving through it). [InstallDelete] runs
; before [Icons], so the current language's copy is written back immediately.
Type: files; Name: "{group}\* {#AppName}.lnk"
; Single-file to shared .NET 10 runtime upgrade cleanup (FMSWIN-1570): drop obsolete root
; single-file native libraries (SetDllDirectoryW searches {app}\ first) and stale app\/dotnet\
; payloads before the current release's files are written back by [Files].
Type: files; Name: "{app}\D3DCompiler_47_cor3.dll"
Type: files; Name: "{app}\PenImc_cor3.dll"
Type: files; Name: "{app}\PresentationNative_cor3.dll"
Type: files; Name: "{app}\vcruntime140_cor3.dll"
Type: files; Name: "{app}\wpfgfx_cor3.dll"
Type: filesandordirs; Name: "{app}\dotnet"
Type: filesandordirs; Name: "{app}\app"

; Shortcuts point at the exe that RUNS on this machine: the x64 mainline on
; Windows 10 1607+, the 32-bit sibling on Windows 7/8.1 (both are installed).
[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Check: UseModernExe
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeNameX86}"; Check: UseLegacyExe
; The Share Manager - the program that drives the SFTP worker (and, on a machine
; running the Server edition, the service). Until this entry existed it could only be
; reached from inside the viewer or from its own tray icon, so a user who had closed
; the icon, or whose logon autostart never fired, had no way left to open it at all.
; Named exactly like its window title (component first, product as suffix); there is
; no colon in it, which matters because a Start-menu item IS a file.
; "--show" is not optional: a bare launch deliberately obeys the manager's own
; "open the window at startup" option, which is OFF by default, so without it the
; Start-menu item would start a tray-only process and read as a click that did nothing.
Name: "{group}\{#ShareManagerName}"; Filename: "{app}\FastMediaSorterCompanion.exe"; Parameters: "--show"; Comment: "{cm:ShareManagerComment}"; Components: share scheduled
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
; The viewer gets a desktop shortcut on every install, including silent installs and
; upgrades where an earlier run remembered the old unchecked desktop task.
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Check: UseModernExe
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeNameX86}"; Check: UseLegacyExe
; Same "--show" reasoning as the Start-menu entry above. No UseModernExe/UseLegacyExe
; check: the Share Manager is x64 .NET 10 only, which is why the component itself
; carries MinVersion 10.0.14393 - on the machines the x86 viewer exists for there is
; nothing here to point at.
Name: "{autodesktop}\{#ShareManagerName}"; Filename: "{app}\FastMediaSorterCompanion.exe"; Parameters: "--show"; Comment: "{cm:ShareManagerComment}"; Tasks: sharedesktopicon; Components: share scheduled

[Run]
Filename: "https://serzhyale.github.io/FileDO/commander/"; Description: "{cm:OpenFileDoCommander}"; Flags: postinstall unchecked skipifsilent shellexec runasoriginaluser
Filename: "{app}\{#AppExeName}"; Parameters: "--wallpaper-install"; Description: "{cm:InstallWallpaper}"; Flags: nowait postinstall unchecked skipifsilent runasoriginaluser; Check: UseModernExe
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; Check: UseModernExe
Filename: "{app}\{#AppExeNameX86}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; Check: UseLegacyExe

[UninstallDelete]
; What the viewer downloads and caches at run time under its per-user state root,
; %LOCALAPPDATA%\SZA\FastMediaSorter (AppPaths.LocalAppDataRoot, shared by both exes).
; This used to name "{localappdata}\FastMediaSorter_LITE", a folder no version writes,
; so hundreds of MB of runtimes, models and caches outlived every uninstall. Each line
; is a folder the source writes today:
;   optional-runtime  OCR and VLC natives downloaded on demand (OptionalRuntimeManager)
;   ffmpeg            FFmpeg downloaded for "convert to video" (OptionalRuntimeManager)
;   tessdata(-best)   OCR language models downloaded on demand (OcrPaths)
;   ocr-cache         OCR + translation result cache (OcrPaths.OcrCacheDir, TranslationCache)
;   decode-cache      decoded AVIF/HEIC/animated-WEBP frames (DecodeCacheStore)
;   archive-cache     entries extracted from an open ZIP/CBZ (ArchivePaths)
;   browser-translate-cache  pages OCR'd for the browser hand-off (DocHtmlTranslateLauncher)
;   downloads         Ollama installer and model downloads (OllamaManager)
;   remote-cache      files a remote resource is materialised to (RemoteCachePaths)
;   logs              current.log when the exe's own folder is not writable (AppFileLogger)
; Only runtimes, models, caches and logs - never the root. The user's settings (the
; registry hive SZA\FastMediaSorter) and the Recycle-Bin index STAY on uninstall, by
; owner decision 2026-09-25 (ticket 055 I-10), so a reinstall finds them. The two
; dirifempty lines remove the root only when nothing else is left in it.
; The Share Manager's state (%LOCALAPPDATA%\FastMediaSorterCompanion) is NEVER listed:
; it holds the host key paired phones pinned.
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\optional-runtime"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\ffmpeg"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\tessdata"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\tessdata-best"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\ocr-cache"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\decode-cache"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\archive-cache"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\browser-translate-cache"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\downloads"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\remote-cache"
Type: filesandordirs; Name: "{localappdata}\SZA\FastMediaSorter\logs"
Type: dirifempty; Name: "{localappdata}\SZA\FastMediaSorter"
Type: dirifempty; Name: "{localappdata}\SZA"
; The run-time logs written next to the exes (AppFileLogger / the Share Manager's
; logger) and their rolled-over copies are not [Files] entries, so without these the
; install folder itself survived every uninstall.
Type: files; Name: "{app}\current.log"
Type: files; Name: "{app}\previous.log"
Type: files; Name: "{app}\companion.log"
Type: files; Name: "{app}\companion.log.old"
Type: files; Name: "{app}\viewer-*.log"
Type: files; Name: "{app}\companion-*.log"
; The server-features consent marker is written post-install (not tracked by
; [Files]), so remove it explicitly. The firewall rule itself is deleted in
; CurUninstallStepChanged below.
Type: files; Name: "{app}\companion\server-features.enabled"
Type: files; Name: "{app}\companion\firewall-prepared.marker"
; Shared .NET 10 runtime and managed app\ payloads are wholly installer-owned (FMSWIN-1570).
Type: filesandordirs; Name: "{app}\dotnet"
Type: filesandordirs; Name: "{app}\app"
#ifndef NoExchange
; The exchange tree is wholly ours (the five package files), so the folder goes with it even when
; something stray was written beside them. The server's DATA (certificate identity, settings, log)
; lives under %LOCALAPPDATA%\FastMediaSorterExchange and is never listed here: it holds the identity
; paired producers pinned, the same rule as the Share Manager's state. The firewall rule is removed
; in CurUninstallStepChanged below.
Type: filesandordirs; Name: "{app}\exchange"
#endif

; SIBLING-INVOCATION 0.1 rule 1 (FMSWIN-0907): one per-user install record per program, removed by the
; uninstaller. ManifestVersion is the program's APP-COMMANDS cliVersion; keep these two defines equal to
; ViewerCommandTable.CliVersion and ShareManagerCommandTable.CliVersion (SiblingInstallRecordTests holds it).
#define ViewerCliVersion "1.21"
#define ShareManagerCliVersion "1.38"
[Registry]
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Exe"; ValueData: "{app}\{#AppExeName}"; Flags: uninsdeletekey; Check: UseModernExe
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Channel"; ValueData: "installer"; Check: UseModernExe
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Version"; ValueData: "{#Version}"; Check: UseModernExe
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "ManifestVersion"; ValueData: "{#ViewerCliVersion}"; Check: UseModernExe
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Exe"; ValueData: "{app}\FastMediaSorterCompanion.exe"; Flags: uninsdeletekey; Components: share scheduled
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Channel"; ValueData: "installer"; Components: share scheduled
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Version"; ValueData: "{#Version}"; Components: share scheduled
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "ManifestVersion"; ValueData: "{#ShareManagerCliVersion}"; Components: share scheduled

[UninstallRun]
; FMSWIN-0931: the optional scheduled-operations service this copy registered goes with it (spec 222 7.7).
Filename: "{app}\FastMediaSorterCompanion.exe"; Parameters: "--remove-scheduled-service"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveScheduledService"
; FMSWIN-1088: stop the live wallpaper host and remove its HKCU\...\Run entry on uninstall.
Filename: "{app}\{#AppExeName}"; Parameters: "--wallpaper-uninstall"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveWallpaper"; Check: UseModernExe

[Code]
const
  CompanionSiteUrl = 'https://serzhyale.github.io/doc-html-translate/';
  SiteBaseUrl = 'https://serzhyale.github.io/FastMediaSorter_Lite/';
  AndroidGuideUrl = 'https://serzhyale.github.io/FastMediaSorter_Lite/publish-folders-android.html';
  AndroidAppBaseUrl = 'https://serzhyale.github.io/FastMediaSorter_mob_v2/';
  { The Server edition's SCM service name (frozen). Detected here only - this
    installer never registers, starts or removes it. }
  ShareServiceName = 'FastMediaSorterCompanionSFTP';

var
  InstallOptionsPage: TWizardPage;
  RegisterAssociationsCheckBox: TNewCheckBox;
  VideoAssociationsCheckBox: TNewCheckBox;
  DocumentAssociationsCheckBox: TNewCheckBox;
  AssociationsHintLabel: TNewStaticText;
  ServerFeaturesTitleLabel: TNewStaticText;
  ServerFeaturesCheckBox: TNewCheckBox;
  ServerFeaturesHintLabel: TNewStaticText;
  TrustLinkLabel: TNewStaticText;
  ShareGuideLinkLabel: TNewStaticText;
  ShareAppLinkLabel: TNewStaticText;
  CompanionSiteLinkLabel: TNewStaticText;

function IsLanguage(const Lang: String): Boolean;
begin
  Result := CompareText(ActiveLanguage, Lang) = 0;
end;

{ --- Server edition conflict detection (SPECIFICATION_SHARE_SYSTEM_SERVICE.md §1.4) --
  The two editions must never coexist as independent live installations: they would
  compete for the frozen control pipe, the service name, the listen port and the
  persistent host key. This installer only DETECTS the Server edition - it never
  registers, removes or repairs a service. Its job here is to stop and say what to do,
  because the alternative is a machine where sharing intermittently half-works and
  nothing explains why. }

function ShareServiceRegistered: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\' + ShareServiceName);
end;

{ Where the machine-wide share state lives, and - under \bin - the worker copy the
  service runs when always-on hosting was switched on from inside the app. Must match
  ServiceControl.MachineDataDir() and the helper's $BinDirName. }
function MachineShareDataDir: String;
begin
  Result := ExpandConstant('{commonappdata}\FastMediaSorterCompanion');
end;

function ShareServiceImagePath: String;
var
  value: String;
begin
  Result := '';
  if RegQueryStringValue(HKLM, 'SYSTEM\CurrentControlSet\Services\' + ShareServiceName, 'ImagePath', value) then
    Result := value;
end;

{ A registered service is not automatically "the Server edition". Since the Share
  Manager can switch an ordinary installation into always-on hosting, there are two
  kinds of registration to tell apart, and confusing them is what would either block a
  harmless update or delete somebody else's server:
    * ours - the service runs the staged copy under %ProgramData%\..\bin, put there by
      this application's own opt-in. A viewer install/update over it is routine, and an
      uninstall may offer to take the role away again;
    * the separate Server edition - it runs the worker from its own program folder,
      has its own AppId and uninstaller, and this installer must never touch it. }
{ Is the separate Server edition installed as a product? Its own frozen Inno AppId is
  the only reliable answer. The staged-path test below cannot carry this on its own:
  the Server installer stages its worker into the SAME %ProgramData%\..\bin directory
  (that is what lets an update replace a file the service is running), so after one
  Server update the path alone would report somebody else's server as ours. }
function ServerEditionProductInstalled: Boolean;
var
  ServerUninstallKey: String;
begin
  ServerUninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1';
  Result := RegKeyExists(HKLM, ServerUninstallKey) or
            RegKeyExists(HKLM, 'Software\WOW6432Node\' + ServerUninstallKey) or
            RegKeyExists(HKCU, ServerUninstallKey);
end;

function ShareServiceIsAppOwned: Boolean;
begin
  Result := (ShareServiceImagePath <> '') and
            (Pos(Uppercase(MachineShareDataDir + '\' + 'bin'), Uppercase(ShareServiceImagePath)) > 0) and
            (not ServerEditionProductInstalled);
end;

function ServerEditionInstalled: Boolean;
begin
  Result := ShareServiceRegistered and (not ShareServiceIsAppOwned);
end;

{ Is this an update of an installation that is already here, rather than a first one? }
function PreviousInstallationExists: Boolean;
var
  AppUninstallKey: String;
begin
  { The AppId above, as Inno records it: HKCU for a per-user install, HKLM for an
    all-users one (and the 32-bit view on some upgrade paths). }
  AppUninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1';
  Result := RegKeyExists(HKCU, AppUninstallKey) or
            RegKeyExists(HKLM, AppUninstallKey) or
            RegKeyExists(HKLM, 'Software\WOW6432Node\' + AppUninstallKey);
end;

#ifdef NoExchange
{ --- preserving an existing Media Exchange Server selection (FMSWIN-1120) ---------------
  Release builds compile with /DNoExchange while the shipping gate is shut, so Inno Setup
  does not declare `share\exchange`. Upgrading an installation that already recorded it
  would otherwise drop `share\exchange` from ARP (hiding the local exchange server UI and
  making the next exchange-enabled setup skip it). Capture the prior selection in ssInstall
  (only when the parent `share` component stays selected) and restore it in ssPostInstall. }
var
  PrevExchangeComponentSelected: Boolean;

function CurrentUserUninstallRoot: Integer;
begin
  if IsAdminInstallMode then
    Result := HKLM
  else
    Result := HKCU;
end;

function UserEditionUninstallKey: String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1';
end;

function CsvListHasToken(const Csv, Token: String): Boolean;
var
  Rest, Item: String;
  CommaPos: Integer;
begin
  Result := False;
  Rest := Csv;
  while Rest <> '' do
  begin
    CommaPos := Pos(',', Rest);
    if CommaPos > 0 then
    begin
      Item := Trim(Copy(Rest, 1, CommaPos - 1));
      Delete(Rest, 1, CommaPos);
    end
    else
    begin
      Item := Trim(Rest);
      Rest := '';
    end;
    if (Item <> '') and (CompareText(Item, Token) = 0) then
    begin
      Result := True;
      exit;
    end;
  end;
end;

function CsvListEnsureToken(const Csv, Token: String): String;
begin
  Result := Trim(Csv);
  if CsvListHasToken(Result, Token) then
    exit;
  if Result = '' then
    Result := Token
  else
    Result := Result + ',' + Token;
end;

function PreviousUserHasExchangeSelection: Boolean;
var
  SelectedComponents: String;
begin
  Result := RegQueryStringValue(CurrentUserUninstallRoot, UserEditionUninstallKey,
              'Inno Setup: Selected Components', SelectedComponents) and
            CsvListHasToken(SelectedComponents, 'share\exchange');
end;

function ExchangeNotIncludedNoticeText: String;
begin
  if IsLanguage('russian') then
    Result := 'На этом компьютере уже установлен {#ExchangeServerName}, но эта сборка установщика его не включает.' + #13#10#13#10 +
              'Установленный {#ExchangeServerName} останется без обновления, а его отметка в списке установленных компонентов будет сохранена для следующих обновлений.' + #13#10#13#10 +
              'Продолжить обновление остальных компонентов?'
  else if IsLanguage('ukrainian') then
    Result := 'На цьому комп''ютері вже встановлено {#ExchangeServerName}, але ця збірка інсталятора його не містить.' + #13#10#13#10 +
              'Встановлений {#ExchangeServerName} залишиться без оновлення, а його позначка у списку встановлених компонентів буде збережена для наступних оновлень.' + #13#10#13#10 +
              'Продовжити оновлення решти компонентів?'
  else
    Result := '{#ExchangeServerName} is already installed on this computer, but this setup package does not include it.' + #13#10#13#10 +
              'The installed {#ExchangeServerName} will not be updated, and its recorded component selection will be kept for future upgrades.' + #13#10#13#10 +
              'Continue updating the other components?';
end;

procedure CapturePreviousExchangeSelection;
var
  PrevDir, TargetDir, SelectedComponents: String;
begin
  PrevExchangeComponentSelected := False;
  if not WizardIsComponentSelected('share') then
    exit;
  if RegQueryStringValue(CurrentUserUninstallRoot, UserEditionUninstallKey, 'InstallLocation', PrevDir) then
  begin
    PrevDir := RemoveBackslashUnlessRoot(Trim(PrevDir));
    TargetDir := RemoveBackslashUnlessRoot(Trim(ExpandConstant('{app}')));
    if (PrevDir <> '') and (CompareText(PrevDir, TargetDir) <> 0) and
       (not FileExists(ExpandConstant('{app}\exchange\fms-exchange-server.exe'))) then
      exit;
  end;
  if RegQueryStringValue(CurrentUserUninstallRoot, UserEditionUninstallKey,
       'Inno Setup: Selected Components', SelectedComponents) then
    PrevExchangeComponentSelected := CsvListHasToken(SelectedComponents, 'share\exchange');
  if PrevExchangeComponentSelected then
    Log('This setup does not include {#ExchangeServerName}; preserving prior share\exchange ARP selection without updating exchange files.');
end;

procedure RestorePreviousExchangeSelection;
var
  CurrentValue, UpdatedValue: String;
begin
  if not PrevExchangeComponentSelected then
    exit;
  CurrentValue := '';
  RegQueryStringValue(CurrentUserUninstallRoot, UserEditionUninstallKey,
    'Inno Setup: Selected Components', CurrentValue);
  UpdatedValue := CsvListEnsureToken(CurrentValue, 'share\exchange');
  if RegWriteStringValue(CurrentUserUninstallRoot, UserEditionUninstallKey,
       'Inno Setup: Selected Components', UpdatedValue) then
    Log('Preserved share\exchange in Inno Setup: Selected Components (' + UpdatedValue + ').')
  else
    Log('WARNING: failed to preserve share\exchange in Inno Setup: Selected Components.');
end;
#endif

function ServerEditionConflictText: String;
begin
  if IsLanguage('russian') then
    Result := 'На этом компьютере установлена СЕРВЕРНАЯ редакция общего доступа: папки раздаёт служба Windows, которая работает без входа в систему.' + #13#10#13#10 +
              'Установка обычной (пользовательской) редакции поверх неё не остановлена - просмотрщик поставится как обычно. Но раздачей по-прежнему будет управлять служба: Менеджер общего доступа откроется как пульт управления и не станет запускать второй сервер.' + #13#10#13#10 +
              'Чтобы вернуться к пользовательскому режиму, откройте Менеджер общего доступа -> «Настройки менеджера..» -> «Хостинг» -> «Вернуться к пользовательской редакции..» (потребуются права администратора).'
  else if IsLanguage('ukrainian') then
    Result := 'На цьому комп''ютері встановлено СЕРВЕРНУ редакцію спільного доступу: теки роздає служба Windows, яка працює без входу в систему.' + #13#10#13#10 +
              'Встановлення звичайної (користувацької) редакції поверх неї не зупинено - переглядач встановиться як завжди. Але роздачею й далі керуватиме служба: Менеджер спільного доступу відкриється як пульт керування й не запускатиме другий сервер.' + #13#10#13#10 +
              'Щоб повернутися до користувацького режиму, відкрийте Менеджер спільного доступу -> «Налаштування менеджера..» -> «Хостинг» -> «Повернутися до користувацької редакції..» (потрібні права адміністратора).'
  else
    Result := 'The SERVER edition of folder sharing is installed on this computer: a Windows service serves the folders and keeps running with nobody signed in.' + #13#10#13#10 +
              'Installing the regular (User) edition over it is not blocked - the viewer installs as usual. But the service stays in charge of sharing: the Share Manager opens as a management console and will not start a second server.' + #13#10#13#10 +
              'To go back to User mode, open the Share Manager -> "Manager settings.." -> "Hosting" -> "Return to the User edition.." (administrator rights are required).';
end;

function ServerEditionSilentText: String;
begin
  if IsLanguage('russian') then
    Result := 'Обнаружена серверная редакция общего доступа (служба Windows). Тихая установка остановлена, чтобы не менять работающую конфигурацию сервера без подтверждения. Запустите установщик в обычном режиме или передайте /ALLOWSERVEREDITION, чтобы продолжить.'
  else if IsLanguage('ukrainian') then
    Result := 'Виявлено серверну редакцію спільного доступу (служба Windows). Тиху установку зупинено, щоб не змінювати робочу конфігурацію сервера без підтвердження. Запустіть установник у звичайному режимі або передайте /ALLOWSERVEREDITION, щоб продовжити.'
  else
    Result := 'The Server edition of folder sharing (a Windows service) was detected. This silent installation was stopped so a working server configuration is not changed without confirmation. Run Setup interactively, or pass /ALLOWSERVEREDITION to continue.';
end;

function ShareServiceRemovalPromptText: String;
begin
  if IsLanguage('russian') then
    Result := 'На этом компьютере раздача папок включена как служба Windows: она работает без входа в систему и продолжит раздавать выбранные папки даже после удаления программы.' + #13#10#13#10 +
              'Убрать службу вместе с программой? Понадобятся права администратора.' + #13#10#13#10 +
              'Настройки и ключ узла при этом сохраняются, так что после повторной установки раздачу можно включить снова, и уже подключённые телефоны не придётся подключать заново.'
  else if IsLanguage('ukrainian') then
    Result := 'На цьому комп''ютері роздачу тек увімкнено як службу Windows: вона працює без входу в систему й продовжить роздавати вибрані теки навіть після видалення програми.' + #13#10#13#10 +
              'Прибрати службу разом із програмою? Знадобляться права адміністратора.' + #13#10#13#10 +
              'Налаштування та ключ вузла при цьому зберігаються, тож після повторного встановлення роздачу можна ввімкнути знову, і вже підключені телефони не доведеться підключати наново.'
  else
    Result := 'Folder sharing is switched on as a Windows service on this computer: it runs with nobody signed in and would keep serving the selected folders after the program is removed.' + #13#10#13#10 +
              'Remove the service together with the program? Administrator rights are required.' + #13#10#13#10 +
              'Your settings and the host key are kept either way, so a later reinstall can turn sharing back on without re-pairing the phones that are already connected.';
end;

{ Asked before the per-user uninstall's one UAC prompt - the prompt itself says only
  that something wants elevation, never what for. }
function ServerFirewallRemovalPromptText: String;
begin
  if IsLanguage('russian') then
    Result := 'Для общего доступа к папкам в брандмауэр Windows было добавлено правило для компонента раздачи этой программы. Удалить его можно только с правами администратора, поэтому Windows один раз спросит подтверждение.' + #13#10#13#10 +
              'Удалить правило брандмауэра? Если ответить «Нет», оно останется в брандмауэре Защитника Windows под именем «FastMediaSorter Companion SFTP», и его можно будет удалить там позже.'
  else if IsLanguage('ukrainian') then
    Result := 'Для спільного доступу до тек у брандмауер Windows було додано правило для компонента роздачі цієї програми. Видалити його можна лише з правами адміністратора, тому Windows один раз попросить підтвердження.' + #13#10#13#10 +
              'Видалити правило брандмауера? Якщо відповісти «Ні», воно залишиться в брандмауері Захисника Windows під назвою «FastMediaSorter Companion SFTP», і його можна буде видалити там пізніше.'
  else
    Result := 'Folder sharing added a Windows Firewall rule for this program''s sharing component. Only administrator rights can remove it, so Windows will ask for approval once.' + #13#10#13#10 +
              'Remove the firewall rule? If you answer No, it stays in Windows Defender Firewall as "FastMediaSorter Companion SFTP" and can be deleted there later.';
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if ServerEditionInstalled then
  begin
    { Silent (winget / scripted) installs must fail CLEARLY rather than quietly land a
      second sharing host on a server. An explicit, documented flag opts out. }
    if WizardSilent then
    begin
      { ..but an UPDATE of an installation that is already on this machine is not that
        case, and blocking it was a real trap: winget passes no such flag, so on every
        machine running the Server edition `winget upgrade` failed permanently and the
        viewer could never be updated again through the channel that installed it. An
        update replaces viewer files and touches nothing the service owns - the Share
        Manager already connects to the service instead of spawning a second worker.
        A FIRST silent install still stops. }
      if (not PreviousInstallationExists) and
         (CompareText(ExpandConstant('{param:ALLOWSERVEREDITION|no}'), 'no') = 0) then
      begin
        SuppressibleMsgBox(ServerEditionSilentText, mbError, MB_OK, IDOK);
        Result := False;
        exit;
      end;
    end
    else
    begin
      { Interactive: explain the consequence and let the user decide. Installing the
        viewer over a Server edition is legitimate - the two only collide over HOSTING,
        and the Share Manager already resolves that by connecting instead of spawning. }
      if SuppressibleMsgBox(ServerEditionConflictText, mbInformation, MB_OKCANCEL, IDOK) <> IDOK then
      begin
        Result := False;
        exit;
      end;
    end;
  end;
#ifdef NoExchange
  if PreviousUserHasExchangeSelection then
  begin
    Log('Existing User installation includes {#ExchangeServerName}, which is not part of this setup and will not be updated.');
    if not WizardSilent then
      Result := SuppressibleMsgBox(ExchangeNotIncludedNoticeText, mbInformation, MB_OKCANCEL, IDOK) = IDOK;
  end;
#endif
end;

{ Can the x64 mainline actually run here? Its bundled .NET 10 runtime requires
  Windows 10 1607 (build 14393) or newer, while this installer still accepts
  Windows 7 (MinVersion=6.1). On anything older the 32-bit net48 sibling is the
  working viewer, so shortcuts, the post-install launch and the file associations
  are pointed at it instead. Both exes are always installed. Windows 11 reports
  Major=10 with a higher build, so the >= 14393 test covers it. }
function UseModernExe: Boolean;
var
  Version: TWindowsVersion;
begin
  GetWindowsVersionEx(Version);
  Result := (Version.Major > 10) or ((Version.Major = 10) and (Version.Build >= 14393));
end;

function UseLegacyExe: Boolean;
begin
  Result := not UseModernExe;
end;

{ Name of the viewer exe this machine should actually launch. }
function PrimaryExeName: String;
begin
  if UseModernExe then
    Result := '{#AppExeName}'
  else
    Result := '{#AppExeNameX86}';
end;

function PrimaryExePath: String;
begin
  Result := ExpandConstant('{app}\') + PrimaryExeName;
end;

function OptionsPageTitleText: String;
begin
  if IsLanguage('russian') then
    Result := 'Параметры установки'
  else if IsLanguage('ukrainian') then
    Result := 'Параметри встановлення'
  else
    Result := 'Installation options';
end;

{ Deliberately does not spell the product name: this text lands in the wizard's page
  description, whose treatment of an ampersand is not ours to rely on. The labels this
  page builds itself use {#AppNameLabel} (doubled ampersand). The question the three
  association checkboxes answer lives here, not in a bold label of its own - that label
  was folded into this line to keep the added video and document lines on the screen. }
function OptionsPageDescriptionText: String;
begin
  if IsLanguage('russian') then
    Result := 'Выберите типы файлов, которые программа должна открывать по умолчанию, и обратите внимание на рекомендуемый companion-проект.'
  else if IsLanguage('ukrainian') then
    Result := 'Виберіть типи файлів, які програма має відкривати типово, і зверніть увагу на рекомендований companion-проєкт.'
  else
    Result := 'Choose the file types the program should open by default, and see the recommended companion project.';
end;

{ Names only what RegisterRequestedImageAssociations claims on THIS machine: HEIC,
  HEIF, AVIF and JXL need the x64 mainline's decoder, so the x86 fallback (Windows 7/8.1)
  does not get them, and SVG is claimed nowhere - neither viewer displays it. }
function ImageAssociationsText: String;
begin
  if UseModernExe then
  begin
    if IsLanguage('russian') then
      Result := 'Изображения - JPG, PNG, GIF, BMP, TIFF, WEBP, HEIC, HEIF, AVIF и JXL'
    else if IsLanguage('ukrainian') then
      Result := 'Зображення - JPG, PNG, GIF, BMP, TIFF, WEBP, HEIC, HEIF, AVIF і JXL'
    else
      Result := 'Images - JPG, PNG, GIF, BMP, TIFF, WEBP, HEIC, HEIF, AVIF, and JXL';
  end
  else
  begin
    if IsLanguage('russian') then
      Result := 'Изображения - JPG, PNG, GIF, BMP, TIFF и WEBP'
    else if IsLanguage('ukrainian') then
      Result := 'Зображення - JPG, PNG, GIF, BMP, TIFF і WEBP'
    else
      Result := 'Images - JPG, PNG, GIF, BMP, TIFF, and WEBP';
  end;
end;

{ The playback list both exes share (video_File_Extensions in Main_Form.vb); audio
  extensions are part of it, so the line names video and audio together. }
function VideoAssociationsText: String;
begin
  if IsLanguage('russian') then
    Result := 'Видео и аудио - MP4, MKV, AVI, MOV, WEBM, MP3 и другие форматы'
  else if IsLanguage('ukrainian') then
    Result := 'Відео та аудіо - MP4, MKV, AVI, MOV, WEBM, MP3 та інші формати'
  else
    Result := 'Video and audio - MP4, MKV, AVI, MOV, WEBM, MP3, and other formats';
end;

{ "Previews" is the shipped capability's name (POSITIONING.md: the document previews
  are named as previews, no promise markers). The checkbox exists only where the
  x64 mainline runs - see RegisterRequestedDocumentAssociations. }
function DocumentAssociationsText: String;
begin
  if IsLanguage('russian') then
    Result := 'Документы - просмотр PDF и EPUB'
  else if IsLanguage('ukrainian') then
    Result := 'Документи - перегляд PDF та EPUB'
  else
    Result := 'Documents - PDF and EPUB previews';
end;

function AssociationsHintText: String;
begin
  if IsLanguage('russian') then
    Result := 'Windows 10/11 может дополнительно попросить подтвердить выбор в "Приложениях по умолчанию".'
  else if IsLanguage('ukrainian') then
    Result := 'Windows 10/11 може додатково попросити підтвердити вибір у "Типових програмах".'
  else
    Result := 'Windows 10/11 may still ask you to confirm this once in Default Apps.';
end;

function ServerFeaturesTitleText: String;
begin
  if IsLanguage('russian') then
    Result := 'Общий доступ к папкам для Android (SFTP-сервер)'
  else if IsLanguage('ukrainian') then
    Result := 'Спільний доступ до папок для Android (SFTP-сервер)'
  else
    Result := 'Folder sharing for Android (SFTP server)';
end;

function ServerFeaturesCheckboxText: String;
begin
  if IsLanguage('russian') then
    Result := 'Включить общий доступ и открыть Менеджер общего доступа сразу после установки'
  else if IsLanguage('ukrainian') then
    Result := 'Увімкнути спільний доступ і відкрити Менеджер спільного доступу одразу після встановлення'
  else
    Result := 'Turn on folder sharing and open the Share Manager right after installation';
end;

function ServerFeaturesHintText: String;
begin
  { The last sentence is the way back (INSTALL-TRUST rule 5, ticket 037 Ф-4): the
    firewall rule this option adds has an undo that is not an uninstall. It replaced
    "can also be enabled later" rather than joining it - this page has no height to spare. }
  if IsLanguage('russian') then
    Result := 'Позволяет телефону Android открывать выбранные вами папки этого ПК по сети (SFTP). Для этого добавляется одно разрешение в брандмауэр Windows, а по завершении установки откроется Менеджер общего доступа, чтобы вы выбрали папку и запустили сервер. Включить можно и позже, в самом Менеджере общего доступа, - и там же выключить: «Настройки менеджера» -> «Сеть» -> «Выключить функции сервера..».'
  else if IsLanguage('ukrainian') then
    Result := 'Дозволяє телефону Android відкривати вибрані вами теки цього ПК по мережі (SFTP). Для цього додається один дозвіл у брандмауер Windows, а після завершення встановлення відкриється Менеджер спільного доступу, щоб ви вибрали теку й запустили сервер. Увімкнути можна й пізніше, у самому Менеджері спільного доступу, - і там само вимкнути: «Налаштування менеджера» -> «Мережа» -> «Вимкнути функції сервера..».'
  else
    Result := 'Lets an Android phone open the folders you pick on this PC over the network (SFTP). This adds one Windows Firewall exception, and the Share Manager opens when setup finishes so you can pick a folder and start the server. You can also turn it on later in the Share Manager - and off again there: "Manager settings" -> "Network" -> "Switch off server features..".';
end;

{ Shown when Setup itself is not elevated. The option is NOT withdrawn there: the whole
  privileged part of it is one firewall rule, so instead of sending the user away to do
  it later, Setup asks Windows for that single step at the end - one UAC prompt, nothing
  else elevated. }
function ServerFeaturesElevationHintText: String;
begin
  if IsLanguage('russian') then
    Result := 'Установка идёт без прав администратора, поэтому в конце Windows один раз спросит подтверждение - только для правила брандмауэра. Откажетесь - программа всё равно установится полностью. При удалении программы Windows спросит ещё раз - чтобы убрать правило.'
  else if IsLanguage('ukrainian') then
    Result := 'Встановлення йде без прав адміністратора, тож наприкінці Windows один раз запитає підтвердження - лише для правила брандмауера. Відмовитеся - програма все одно встановиться повністю. Під час видалення програми Windows запитає ще раз - щоб прибрати правило.'
  else
    Result := 'Setup is running without administrator rights, so at the end Windows will ask for approval once - only for the firewall rule. Decline it and the program still installs in full. Uninstalling asks once more, to remove the rule.';
end;

function ServerFeaturesElevationFailedText: String;
begin
  if IsLanguage('russian') then
    Result := 'Общий доступ не включён: подтверждение администратора не получено.' + #13#10#13#10 +
              'Программа установлена полностью, включая компонент раздачи. Включить общий доступ можно в любой момент: Менеджер общего доступа -> «Включить функции сервера..».'
  else if IsLanguage('ukrainian') then
    Result := 'Спільний доступ не ввімкнено: підтвердження адміністратора не отримано.' + #13#10#13#10 +
              'Програму встановлено повністю, включно з компонентом роздачі. Увімкнути спільний доступ можна будь-коли: Менеджер спільного доступу -> «Увімкнути функції сервера..».'
  else
    Result := 'Folder sharing was not enabled: administrator approval was not given.' + #13#10#13#10 +
              'The program is fully installed, the sharing component included. You can turn sharing on at any time: Share Manager -> "Enable server features..".';
end;

function ServerFeaturesNeedsShareHintText: String;
begin
  if IsLanguage('russian') then
    Result := 'Недоступно: компонент "Компаньон Android Folder Share" не выбран на странице компонентов. Выберите его там, чтобы включить эту опцию.'
  else if IsLanguage('ukrainian') then
    Result := 'Недоступно: компонент "Компаньйон Android Folder Share" не вибрано на сторінці компонентів. Виберіть його там, щоб увімкнути цю опцію.'
  else
    Result := 'Unavailable: the Android Folder Share companion is not selected on the components page. Select it there to enable this option.';
end;

function ShareGuideUrl: String;
begin
  { The guide page reads a ?lang= query param (added alongside this feature) that
    overrides its default browser/localStorage language detection, so the link can
    land the reader on the section matching the installer's own language. }
  if IsLanguage('russian') then
    Result := AndroidGuideUrl + '?lang=ru'
  else if IsLanguage('ukrainian') then
    Result := AndroidGuideUrl + '?lang=uk'
  else
    Result := AndroidGuideUrl;
end;

function ShareAppUrl: String;
begin
  { Mirrors the language-specific pages the guide page itself links to in its
    footer (index-ru.html / index-uk.html) - no query-param support needed here,
    the Android app's own site already ships per-language pages. }
  if IsLanguage('russian') then
    Result := AndroidAppBaseUrl + 'index-ru.html'
  else if IsLanguage('ukrainian') then
    Result := AndroidAppBaseUrl + 'index-uk.html'
  else
    Result := AndroidAppBaseUrl;
end;

{ The install-trust page (INSTALL-TRUST rule 7, ticket 037 Ф-4): the options page is
  where Setup asks for its one optional elevation, so it links the page that itemizes
  every elevation and its undo. Per-language page, like the guide link above. }
function TrustPageUrl: String;
begin
  if IsLanguage('russian') then
    Result := SiteBaseUrl + 'lang/ru/trust.html'
  else if IsLanguage('ukrainian') then
    Result := SiteBaseUrl + 'lang/uk/trust.html'
  else
    Result := SiteBaseUrl + 'trust.html';
end;

function TrustLinkText: String;
begin
  if IsLanguage('russian') then
    Result := 'Почему Windows предупреждает и зачем нужны права администратора'
  else if IsLanguage('ukrainian') then
    Result := 'Чому Windows попереджає і навіщо потрібні права адміністратора'
  else
    Result := 'Why Windows warns, and what administrator rights are used for';
end;

function ShareGuideLinkText: String;
begin
  if IsLanguage('russian') then
    Result := 'Инструкция: как открыть папки для Android-телефона'
  else if IsLanguage('ukrainian') then
    Result := 'Інструкція: як відкрити папки для Android-телефону'
  else
    Result := 'Guide: how to share folders with an Android phone';
end;

function ShareAppLinkText: String;
begin
  if IsLanguage('russian') then
    Result := 'Скачать приложение FastMediaSorter для Android'
  else if IsLanguage('ukrainian') then
    Result := 'Завантажити застосунок FastMediaSorter для Android'
  else
    Result := 'Get the FastMediaSorter Android app';
end;

{ One line, in the same list as the two Android links above. }
function CompanionSiteLinkText: String;
begin
  if IsLanguage('russian') then
    Result := 'doc-html-translate: перевод текста на картинках и документов в HTML'
  else if IsLanguage('ukrainian') then
    Result := 'doc-html-translate: переклад тексту на зображеннях і документів у HTML'
  else
    Result := 'doc-html-translate: translate text in images, convert documents to HTML';
end;

{ Shared by all three association options (images, video and audio, documents). }
function AssociationWriteErrorText: String;
begin
  if IsLanguage('russian') then
    Result := 'Не удалось полностью зарегистрировать {#AppName} для всех выбранных форматов.'
  else if IsLanguage('ukrainian') then
    Result := 'Не вдалося повністю зареєструвати {#AppName} для всіх вибраних форматів.'
  else
    Result := '{#AppName} could not be fully registered for all selected formats.';
end;

function BuildAppCommand: String;
begin
  Result := AddQuotes(PrimaryExePath) + ' "%1"';
end;

function BuildAppIcon: String;
begin
  Result := AddQuotes(PrimaryExePath) + ',0';
end;

procedure ConfigureWrappedLabel(LabelControl: TNewStaticText; ATop: Integer; const ACaption: String; ABold: Boolean);
begin
  LabelControl.Parent := InstallOptionsPage.Surface;
  LabelControl.Left := 0;
  LabelControl.Top := ATop;
  LabelControl.Width := InstallOptionsPage.SurfaceWidth;
  LabelControl.AutoSize := False;
  LabelControl.WordWrap := True;
  LabelControl.Caption := ACaption;
  if ABold then
    LabelControl.Font.Style := [fsBold];
  WizardForm.AdjustLabelHeight(LabelControl);
end;

procedure OpenCompanionSite(Sender: TObject);
var
  ResultCode: Integer;
begin
  ShellExec('open', CompanionSiteUrl, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

procedure OpenTrustPage(Sender: TObject);
var
  ResultCode: Integer;
begin
  ShellExec('open', TrustPageUrl, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

procedure OpenShareGuide(Sender: TObject);
var
  ResultCode: Integer;
begin
  ShellExec('open', ShareGuideUrl, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

procedure OpenShareApp(Sender: TObject);
var
  ResultCode: Integer;
begin
  ShellExec('open', ShareAppUrl, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

function ShouldRegisterImageAssociations: Boolean;
begin
  Result := (RegisterAssociationsCheckBox <> nil) and RegisterAssociationsCheckBox.Checked;
end;

function ShouldRegisterVideoAssociations: Boolean;
begin
  Result := (VideoAssociationsCheckBox <> nil) and VideoAssociationsCheckBox.Checked;
end;

function ShouldRegisterDocumentAssociations: Boolean;
begin
  { UseModernExe again here, not only at checkbox creation: the checkbox exists only on
    machines the mainline can run on, and the guard keeps any future call site honest. }
  Result := (DocumentAssociationsCheckBox <> nil) and DocumentAssociationsCheckBox.Checked and UseModernExe;
end;

function ShouldInstallServerFeatures: Boolean;
begin
  { Only when explicitly ticked, and only with the Share component installed - there
    is no worker exe to allow through the firewall otherwise. Elevation is NOT a
    condition any more: a non-elevated Setup asks Windows for the one privileged step
    (see EnableServerFeaturesElevated). In silent/winget installs the page is never
    shown, so Checked stays False and this is a no-op - nothing is ever enabled
    without someone ticking the box. }
  Result := (ServerFeaturesCheckBox <> nil) and ServerFeaturesCheckBox.Checked and WizardIsComponentSelected('share');
end;

{ The single privileged step of the opt-in, performed by the same helper the in-app
  deferred opt-in uses (ServerFeatures.EnableViaElevation), through one ShellExecute
  "runas". Inno cannot elevate a Setup that is already running - the alternative would
  be relaunching the wizard from the start - and it does not need to: only the firewall
  rule needs administrator rights, and everything else this installer writes goes to a
  per-user location. Returns False when the user dismisses the UAC prompt. }
function EnableServerFeaturesElevated: Boolean;
var
  ResultCode: Integer;
  ScriptPath: String;
  Params: String;
begin
  Result := False;
  ScriptPath := ExpandConstant('{app}\enable-share-server.ps1');
  if not FileExists(ScriptPath) then
    exit;
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath + '"' +
            ' -ExePath "' + ExpandConstant('{app}\companion\fms-share-worker.exe') + '"';
  if not ShellExec('runas', 'powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    exit;
  Result := (ResultCode = 0);
end;

function AddServerFirewallRule: Boolean;
var
  ResultCode: Integer;
  TcpOk: Boolean;
  UdpOk: Boolean;
  Exe: String;
begin
  Result := False;
  Exe := ExpandConstant('{app}\companion\fms-share-worker.exe');
  if not FileExists(Exe) then
    exit;
  { Idempotent and scoped to THIS program: drop every rule aimed at this exe, then add
    program-scoped TCP and UDP inbound allow rules (survives the worker's listen port and
    prevents Windows Firewall prompts for mDNS/UPnP sockets). profile=domain,private,public
    so a dedicated server on a Public network is covered. Never a delete by name: the name is
    shared with the rule of the Windows service's staged copy, and deleting by name closed the
    service's port while the Share Manager said sharing works (ticket FMSWIN-0372). }
  Exec('netsh', 'advfirewall firewall delete rule name=all program="' + Exe + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  TcpOk := Exec('netsh', 'advfirewall firewall add rule name="FastMediaSorter Companion SFTP" dir=in action=allow program="' + Exe + '" protocol=TCP profile=domain,private,public enable=yes',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
  UdpOk := Exec('netsh', 'advfirewall firewall add rule name="FastMediaSorter Companion SFTP" dir=in action=allow program="' + Exe + '" protocol=UDP profile=domain,private,public enable=yes',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
  Result := TcpOk and UdpOk;
end;

procedure WriteFirewallPreparedMarker;
begin
  { Records that the program-scoped firewall rule was prepared during install so personal
    mode can activate its direct LAN path after linking without a UAC prompt (REMOTE-CONTROL
    0.29 rule 34, Q3). This marker NEVER opens a listening port or enables server features
    on its own (canon invariant 11). Removed via [UninstallDelete]. }
  SaveStringToFile(ExpandConstant('{app}\companion\firewall-prepared.marker'),
    'prepared ' + GetDateTimeString('yyyy/mm/dd hh:nn:ss', '-', ':') + #13#10, False);
end;

procedure WriteServerFeaturesMarker;
begin
  { Machine-side consent record (hive-safe): the non-elevated app reads this as the
    server-features gate. An install-time HKCU write would land in the elevating
    admin's hive, so a marker file is used instead. Removed via [UninstallDelete]. }
  SaveStringToFile(ExpandConstant('{app}\companion\server-features.enabled'),
    'enabled ' + GetDateTimeString('yyyy/mm/dd hh:nn:ss', '-', ':') + #13#10, False);
end;

{ The worker this installation ships - the only program whose firewall rules its
  uninstall may remove. }
function InstalledWorkerExe: String;
begin
  Result := ExpandConstant('{app}\companion\fms-share-worker.exe');
end;

function ShouldPrepareServerFirewallRule: Boolean;
begin
  { REMOTE-CONTROL 0.29 rule 34 (Q3) + canon invariant 11: when Setup already runs elevated
    and installs the Share Manager component (share or scheduled), prepare the program-scoped
    firewall rules up front so personal-mode linking needs zero UAC prompts. Does NOT open
    any port or write server-features.enabled; the worker stays dormant until linked or
    explicitly enabled. }
  Result := (IsAdmin or IsAdminInstallMode) and
            (WizardIsComponentSelected('share') or WizardIsComponentSelected('scheduled')) and
            FileExists(InstalledWorkerExe);
end;

{ Does Windows Firewall hold any rule aimed at this installation's worker - ours by
  name, or one Windows' own "Allow access" prompt wrote? Reading the rules needs no
  administrator rights (deleting them does), so a per-user uninstall asks for approval
  only when there is something to remove. A check that cannot run answers True: one
  prompt too many is cheaper than an inbound allow left behind without a word. }
function FirewallRuleExistsForProgram(const ProgramPath: String): Boolean;
var
  ResultCode: Integer;
  Exe: String;
begin
  Exe := ProgramPath;
  { Single-quoted inside the PowerShell command: an apostrophe in the path is doubled. }
  StringChangeEx(Exe, '''', '''''', True);
  if not Exec('powershell.exe',
    '-NoProfile -ExecutionPolicy Bypass -Command "if (Get-NetFirewallApplicationFilter -Program ''' + Exe +
    ''' -ErrorAction SilentlyContinue) { exit 0 }; if (Get-Command Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue) { exit 3 }; exit 4"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    Result := True;
    exit;
  end;
  Result := (ResultCode <> 3);
end;

function ServerFirewallRuleExists: Boolean;
begin
  Result := FirewallRuleExistsForProgram(InstalledWorkerExe);
end;

{ The per-user uninstall's one elevated step (ticket 037 Ф-3.1): the same helper the
  in-app "Switch off server features.." runs, through one ShellExecute "runas", so the
  rule most users have - a per-user install asked for it at the end of Setup - no longer
  outlives the program. Falls back to an elevated netsh when the helper is absent (the
  Share component was never installed, yet a rule for this path exists). }
function RemoveServerFirewallRuleElevated: Boolean;
var
  ResultCode: Integer;
  ScriptPath: String;
begin
  ScriptPath := ExpandConstant('{app}\enable-share-server.ps1');
  if FileExists(ScriptPath) then
    Result := ShellExec('runas', 'powershell.exe',
      '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath + '" -ExePath "' + InstalledWorkerExe + '" -Disable',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0)
  else
    Result := ShellExec('runas', 'netsh.exe',
      'advfirewall firewall delete rule name=all program="' + InstalledWorkerExe + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure RemoveServerFirewallRule;
var
  ResultCode: Integer;
begin
  { By PROGRAM path only, never by name. The name is shared: the Server edition and an
    always-on role this installation handed to the service carry a rule of the same
    name that points at ANOTHER copy of the worker, and deleting by name took their
    inbound allow away with ours - including the role the user had just chosen to keep.
    By path the delete is precisely scoped (the path is inside the directory this
    uninstall is deleting) and still catches every rule aimed at our exe, whatever its
    name: the first time the worker listens, Windows' own firewall prompt can write one
    named after the program (fms-share-worker), which a delete by name never touched. }
  if IsAdmin or IsAdminInstallMode then
  begin
    { Already elevated: nothing to ask. }
    Exec('netsh', 'advfirewall firewall delete rule name=all program="' + InstalledWorkerExe + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    exit;
  end;

  { A per-user uninstall is not elevated, and netsh cannot delete a rule without
    administrator rights - the plain Exec this used to be failed without a word and left
    the rule most users have in place. Ask for the one step, and say so first. }
  if not ServerFirewallRuleExists then
    exit;
  if UninstallSilent then
  begin
    { A silent uninstall (winget) must never raise a UAC prompt nobody is there to
      answer. The rule stays; the trust page says so, and says how to remove it first. }
    Log('Folder-sharing firewall rule left in place: a silent per-user uninstall cannot ask for administrator approval.');
    exit;
  end;
  if SuppressibleMsgBox(ServerFirewallRemovalPromptText, mbConfirmation, MB_YESNO, IDYES) <> IDYES then
  begin
    Log('Folder-sharing firewall rule left in place: the user chose to keep it.');
    exit;
  end;
  if not RemoveServerFirewallRuleElevated then
    Log('Folder-sharing firewall rule left in place: administrator approval was not given or the helper failed.');
end;

#ifndef NoExchange
{ --- the Media Exchange Server's firewall rule (ticket 143 T-4, ticket 141) ---------------
  The rule is added only by an explicit act in the Share Manager (one UAC prompt, one
  program-scoped inbound allow - never at install), so nothing here adds one. Uninstall takes
  it away, by PROGRAM path (never by name), exactly as the sharing rule is removed above. }
function InstalledExchangeExe: String;
begin
  Result := ExpandConstant('{app}\exchange\fms-exchange-server.exe');
end;

function ExchangeFirewallRemovalPromptText: String;
begin
  if IsLanguage('russian') then
    Result := 'Для компонента {#ExchangeServerName} этой программы в брандмауэр Windows было добавлено правило. Удалить его можно только с правами администратора, поэтому Windows один раз спросит подтверждение.' + #13#10#13#10 +
              'Удалить правило брандмауэра? Если ответить «Нет», оно останется в брандмауэре Защитника Windows под именем «FastMediaSorter Media Exchange Server», и его можно будет удалить там позже.'
  else if IsLanguage('ukrainian') then
    Result := 'Для компонента {#ExchangeServerName} цієї програми у брандмауер Windows було додано правило. Видалити його можна лише з правами адміністратора, тому Windows один раз попросить підтвердження.' + #13#10#13#10 +
              'Видалити правило брандмауера? Якщо відповісти «Ні», воно залишиться в брандмауері Захисника Windows під назвою «FastMediaSorter Media Exchange Server», і його можна буде видалити там пізніше.'
  else
    Result := 'Allowing access to the {#ExchangeServerName} added a Windows Firewall rule for this program''s exchange component. Only administrator rights can remove it, so Windows will ask for approval once.' + #13#10#13#10 +
              'Remove the firewall rule? If you answer No, it stays in Windows Defender Firewall as "FastMediaSorter Media Exchange Server" and can be deleted there later.';
end;

{ The one elevated step of a per-user uninstall: the same helper the Share Manager's "Remove the
  rule.." runs, through one ShellExecute "runas". Falls back to an elevated netsh when the helper
  is absent. }
function RemoveExchangeFirewallRuleElevated: Boolean;
var
  ResultCode: Integer;
  ScriptPath: String;
begin
  ScriptPath := ExpandConstant('{app}\exchange\enable-exchange-server.ps1');
  if FileExists(ScriptPath) then
    Result := ShellExec('runas', 'powershell.exe',
      '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath + '" -ExePath "' + InstalledExchangeExe + '" -Disable',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0)
  else
    Result := ShellExec('runas', 'netsh.exe',
      'advfirewall firewall delete rule name=all program="' + InstalledExchangeExe + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure RemoveExchangeFirewallRule;
var
  ResultCode: Integer;
begin
  { Component never installed: no rule was ever scoped to a program that is not here. }
  if not FileExists(InstalledExchangeExe) then
    exit;
  if IsAdminInstallMode then
  begin
    { Already elevated: nothing to ask. A delete that matches no rule is a harmless no-op. }
    Exec('netsh', 'advfirewall firewall delete rule name=all program="' + InstalledExchangeExe + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    exit;
  end;
  { Per-user: netsh cannot delete without administrator rights. Ask only when a rule exists, and
    say so before the UAC prompt, which never says what for. }
  if not FirewallRuleExistsForProgram(InstalledExchangeExe) then
    exit;
  if UninstallSilent then
  begin
    { A silent uninstall (winget) must never raise a UAC prompt nobody is there to answer. }
    Log('Media Exchange Server firewall rule left in place: a silent per-user uninstall cannot ask for administrator approval.');
    exit;
  end;
  if SuppressibleMsgBox(ExchangeFirewallRemovalPromptText, mbConfirmation, MB_YESNO, IDYES) <> IDYES then
  begin
    Log('Media Exchange Server firewall rule left in place: the user chose to keep it.');
    exit;
  end;
  if not RemoveExchangeFirewallRuleElevated then
    Log('Media Exchange Server firewall rule left in place: administrator approval was not given or the helper failed.');
end;
#endif

{ Opt-in "run the SFTP server right after installation": launch the Share Manager
  (Companion) so the user can pick a folder and start serving. On a fresh install
  nothing is shared yet, so this opens the window rather than the silent --tray
  autostart (which would sit idle). Best-effort - a missing exe is a no-op. }
function LaunchShareManager: Boolean;
var
  ResultCode: Integer;
  Exe: String;
  Launched: Boolean;
begin
  Result := False;
  Exe := ExpandConstant('{app}\FastMediaSorterCompanion.exe');
  if not FileExists(Exe) then
    exit;
  { --show: a bare launch obeys the Share Manager's own "open the manager window at
    startup" option (off by default) and would stay tray-only - here the user has just
    ticked "start sharing after installation", so the window is what was asked for.
    Use ShellExecAsOriginalUser so an elevated or /ALLUSERS Setup launches the Share
    Manager unelevated (TokenElevation = 0); fall back to ShellExec only when Setup
    itself is not running elevated. }
  Launched := False;
  try
    Launched := ShellExecAsOriginalUser('open', Exe, '--show', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ResultCode);
  except
    Log('ShellExecAsOriginalUser failed for Share Manager: ' + GetExceptionMessage);
  end;
  if (not Launched) and (not IsAdmin) then
    Launched := ShellExec('open', Exe, '--show', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ResultCode);
  Result := Launched;
end;

procedure RegisterOpenWithSupport(const Ext: String);
var
  AppKey: String;
begin
  { Keyed by the exe that runs here, so Explorer's "Open with" offers a working
    program on Windows 7/8.1 too (see UseModernExe). }
  AppKey := 'Software\Classes\Applications\' + PrimaryExeName;
  RegWriteStringValue(HKCU, AppKey, 'FriendlyAppName', '{#AppName}');
  RegWriteStringValue(HKCU, AppKey + '\DefaultIcon', '', BuildAppIcon);
  RegWriteStringValue(HKCU, AppKey + '\shell\open\command', '', BuildAppCommand);
  RegWriteStringValue(HKCU, AppKey + '\SupportedTypes', Ext, '');
  RegWriteStringValue(HKCU, 'Software\Classes\' + Ext + '\OpenWithProgids', 'FastMediaSorter.' + Copy(Ext, 2, MaxInt), '');
end;

function RegisterImageAssociation(const Ext, ProgId, Description: String): Boolean;
begin
  Result :=
    RegWriteStringValue(HKCU, 'Software\Classes\' + ProgId, '', Description) and
    RegWriteStringValue(HKCU, 'Software\Classes\' + ProgId + '\DefaultIcon', '', BuildAppIcon) and
    RegWriteStringValue(HKCU, 'Software\Classes\' + ProgId + '\shell\open\command', '', BuildAppCommand) and
    RegWriteStringValue(HKCU, 'Software\Classes\' + Ext, '', ProgId);
  RegisterOpenWithSupport(Ext);
end;

{ The same list the viewer's own "Set as default" button claims, per exe
  (Main_Form.FileAssociation.vb AssociateAllImageFormatsWithThisApp): only formats the
  exe that runs HERE can actually display. .heic/.heif/.avif/.jxl are decoded by the x64
  mainline only (Magick.NET), so they are claimed only when UseModernExe - on Windows
  7/8.1 the associations point at the x86 exe, which would open them to "unsupported
  format". .svg is displayed by neither exe and is never claimed. .tif is claimed on
  both (owner decision 2026-09-25, ticket 055 I-02): both exes read it through GDI+,
  and the viewer's own lists gain .tif in the same change. }
procedure RegisterRequestedImageAssociations;
var
  FailedCount: Integer;
begin
  FailedCount := 0;

  if not RegisterImageAssociation('.jpg', 'FastMediaSorter.jpg', 'JPEG Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.jpeg', 'FastMediaSorter.jpeg', 'JPEG Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.gif', 'FastMediaSorter.gif', 'GIF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.png', 'FastMediaSorter.png', 'PNG Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.bmp', 'FastMediaSorter.bmp', 'BMP Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.tif', 'FastMediaSorter.tif', 'TIFF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.tiff', 'FastMediaSorter.tiff', 'TIFF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.ico', 'FastMediaSorter.ico', 'ICO Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.wmf', 'FastMediaSorter.wmf', 'WMF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.emf', 'FastMediaSorter.emf', 'EMF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.exif', 'FastMediaSorter.exif', 'EXIF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.webp', 'FastMediaSorter.webp', 'WEBP Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  if UseModernExe then
  begin
    if not RegisterImageAssociation('.avif', 'FastMediaSorter.avif', 'AVIF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
    if not RegisterImageAssociation('.heic', 'FastMediaSorter.heic', 'HEIC Image - FastMediaSorter') then FailedCount := FailedCount + 1;
    if not RegisterImageAssociation('.heif', 'FastMediaSorter.heif', 'HEIF Image - FastMediaSorter') then FailedCount := FailedCount + 1;
    if not RegisterImageAssociation('.jxl', 'FastMediaSorter.jxl', 'JXL Image - FastMediaSorter') then FailedCount := FailedCount + 1;
  end;

  if FailedCount > 0 then
    SuppressibleMsgBox(AssociationWriteErrorText, mbError, MB_OK, IDOK);
end;

{ The 18 extensions of video_File_Extensions in Main_Form.vb - the viewer's playback
  list, audio extensions included (.mp3/.wav/.wma/.m4a/.ogg open in it the same way).
  Both exes play the whole list (LibVLC; the x86 fallback adds the IE WebBrowser route),
  so unlike the document line this one is offered on every machine. The same ProgIDs
  the viewer's own Settings -> "default video player" button writes
  (AssociateAllVideoFormatsWithThisApp): keep this list in step with
  video_File_Extensions and with the uninstall block below. }
procedure RegisterRequestedVideoAssociations;
var
  FailedCount: Integer;
begin
  FailedCount := 0;

  if not RegisterImageAssociation('.webm', 'FastMediaSorter.webm', 'WEBM Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.ogg', 'FastMediaSorter.ogg', 'OGG Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.3g2', 'FastMediaSorter.3g2', '3G2 Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mkv', 'FastMediaSorter.mkv', 'MKV Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.3gp', 'FastMediaSorter.3gp', '3GP Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mp4', 'FastMediaSorter.mp4', 'MP4 Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.m4v', 'FastMediaSorter.m4v', 'M4V Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.m4a', 'FastMediaSorter.m4a', 'M4A Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mov', 'FastMediaSorter.mov', 'MOV Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mp3', 'FastMediaSorter.mp3', 'MP3 Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.avi', 'FastMediaSorter.avi', 'AVI Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.wmv', 'FastMediaSorter.wmv', 'WMV Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.asf', 'FastMediaSorter.asf', 'ASF Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mpg', 'FastMediaSorter.mpg', 'MPG Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.mpeg', 'FastMediaSorter.mpeg', 'MPEG Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.flv', 'FastMediaSorter.flv', 'FLV Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.wav', 'FastMediaSorter.wav', 'WAV Video - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.wma', 'FastMediaSorter.wma', 'WMA Video - FastMediaSorter') then FailedCount := FailedCount + 1;

  if FailedCount > 0 then
    SuppressibleMsgBox(AssociationWriteErrorText, mbError, MB_OK, IDOK);
end;

{ PDF and EPUB only. The whole document area - the PDF/EPUB readers, the HTML view and
  the text view - is mainline-only (it compiles out of the net48 fallback), so the
  checkbox this answers is not even created on a machine that would point the
  association at the x86 exe; a .pdf double-click there must not open a program that
  cannot display it. Text and source-code extensions are deliberately NOT claimed
  (browsers, editors and the shell own them), and .fd-sec/.fmsbcast are never
  registered at install. "Previews" is the shipped capability's name (POSITIONING.md). }
procedure RegisterRequestedDocumentAssociations;
var
  FailedCount: Integer;
begin
  FailedCount := 0;

  if not RegisterImageAssociation('.pdf', 'FastMediaSorter.pdf', 'PDF Document - FastMediaSorter') then FailedCount := FailedCount + 1;
  if not RegisterImageAssociation('.epub', 'FastMediaSorter.epub', 'EPUB Document - FastMediaSorter') then FailedCount := FailedCount + 1;

  if FailedCount > 0 then
    SuppressibleMsgBox(AssociationWriteErrorText, mbError, MB_OK, IDOK);
end;

{ FMSWIN-1489: the one-time link file "Add device" saves. A person carries it to this computer and double-clicks it,
  so the type is registered on every install where the x64 mainline runs, with no checkbox: no other program owns
  this extension. The x86 fallback cannot open it. }
procedure RegisterLinkFileAssociation;
begin
  if UseModernExe then
    RegisterImageAssociation('.fmslink', 'FastMediaSorter.fmslink', 'Device link - FastMediaSorter');
end;

procedure RemoveImageAssociation(const Ext, ProgId: String);
var
  CurrentProgId: String;
begin
  if RegQueryStringValue(HKCU, 'Software\Classes\' + Ext, '', CurrentProgId) then
    if CompareText(CurrentProgId, ProgId) = 0 then
      RegDeleteValue(HKCU, 'Software\Classes\' + Ext, '');

  RegDeleteValue(HKCU, 'Software\Classes\' + Ext + '\OpenWithProgids', ProgId);
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\' + ProgId);
end;

{ Earlier versions of this installer claimed .svg on every machine, and .heic/.avif
  on Windows 7/8.1 too, pointed at an exe that cannot display them - a double-click then
  opened to "unsupported format". An upgrade takes those claims back whether or not the
  box is ticked this time. Only OUR registrations are touched: RemoveImageAssociation
  clears an extension's default only while it still names our ProgID. }
procedure WithdrawImageAssociation(const Ext: String);
begin
  RemoveImageAssociation(Ext, 'FastMediaSorter.' + Copy(Ext, 2, MaxInt));
  RegDeleteValue(HKCU, 'Software\Classes\Applications\{#AppExeName}\SupportedTypes', Ext);
  RegDeleteValue(HKCU, 'Software\Classes\Applications\{#AppExeNameX86}\SupportedTypes', Ext);
end;

procedure WithdrawUndisplayableImageAssociations;
begin
  WithdrawImageAssociation('.svg');
  if not UseModernExe then
  begin
    WithdrawImageAssociation('.heic');
    WithdrawImageAssociation('.heif');
    WithdrawImageAssociation('.avif');
  end;
end;

{ The Share Manager's logon autostart (AutostartManager: HKCU Run value
  "FastMediaSorterShare" pointing at FastMediaSorterCompanion.exe, plus the shell's
  StartupApproved record for the same name) is written at run time, so no Registry
  section entry removes it - uninstall left a dead Startup-apps entry Windows tried at
  every logon. Removed only when it points into THIS installation: the Server edition's
  Share Manager, installed elsewhere, writes the same value name. }
procedure RemoveShareManagerAutostart;
var
  RunValue: String;
begin
  if not RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'FastMediaSorterShare', RunValue) then
    exit;
  if Pos(Uppercase(ExpandConstant('{app}\FastMediaSorterCompanion.exe')), Uppercase(RunValue)) = 0 then
    exit;
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'FastMediaSorterShare');
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'FastMediaSorterShare');
end;

{ Re-flows the three links that sit under the sharing hint. That hint is NOT a fixed
  height - it gains a paragraph when Setup is running without administrator rights, and
  the components page can change which text it shows - while these labels are positioned
  by absolute Top. Without this, a grown hint is simply drawn over them (which is exactly
  what happened: the links ended up printed across the middle of the paragraph). }
procedure LayoutOptionsPageLinks;
begin
  if (ServerFeaturesHintLabel = nil) or (TrustLinkLabel = nil) or (ShareGuideLinkLabel = nil) or
     (ShareAppLinkLabel = nil) or (CompanionSiteLinkLabel = nil) then
    exit;
  TrustLinkLabel.Top := ServerFeaturesHintLabel.Top + ServerFeaturesHintLabel.Height + ScaleY(6);
  ShareGuideLinkLabel.Top := TrustLinkLabel.Top + TrustLinkLabel.Height + ScaleY(4);
  ShareAppLinkLabel.Top := ShareGuideLinkLabel.Top + ShareGuideLinkLabel.Height + ScaleY(4);
  CompanionSiteLinkLabel.Top := ShareAppLinkLabel.Top + ShareAppLinkLabel.Height + ScaleY(4);
end;

procedure InitializeWizard;
var
  HintTop: Integer;
begin
  InstallOptionsPage := CreateCustomPage(
    wpSelectTasks,
    OptionsPageTitleText,
    OptionsPageDescriptionText
  );

  { The three association lines this page offers (ticket FMSWIN-0635): images, video
    and audio, documents. All default OFF, per-user, and each registers only what the
    exe that runs HERE can display - see the Register functions. The question they
    answer is the page description; there is no bold prompt label above them, so the
    added lines still fit the screen at 100% scale. }
  RegisterAssociationsCheckBox := TNewCheckBox.Create(WizardForm);
  RegisterAssociationsCheckBox.Parent := InstallOptionsPage.Surface;
  RegisterAssociationsCheckBox.Left := 0;
  RegisterAssociationsCheckBox.Top := 0;
  RegisterAssociationsCheckBox.Width := InstallOptionsPage.SurfaceWidth;
  RegisterAssociationsCheckBox.Height := ScaleY(22);
  RegisterAssociationsCheckBox.Checked := False;
  RegisterAssociationsCheckBox.Caption := ImageAssociationsText;

  VideoAssociationsCheckBox := TNewCheckBox.Create(WizardForm);
  VideoAssociationsCheckBox.Parent := InstallOptionsPage.Surface;
  VideoAssociationsCheckBox.Left := 0;
  VideoAssociationsCheckBox.Top := RegisterAssociationsCheckBox.Top + RegisterAssociationsCheckBox.Height + ScaleY(4);
  VideoAssociationsCheckBox.Width := InstallOptionsPage.SurfaceWidth;
  VideoAssociationsCheckBox.Height := ScaleY(20);
  VideoAssociationsCheckBox.Checked := False;
  VideoAssociationsCheckBox.Caption := VideoAssociationsText;

  { Created only where the x64 mainline runs: on Windows 7/8.1 the associations would
    point at the x86 exe, which has no document area at all. }
  if UseModernExe then
  begin
    DocumentAssociationsCheckBox := TNewCheckBox.Create(WizardForm);
    DocumentAssociationsCheckBox.Parent := InstallOptionsPage.Surface;
    DocumentAssociationsCheckBox.Left := 0;
    DocumentAssociationsCheckBox.Top := VideoAssociationsCheckBox.Top + VideoAssociationsCheckBox.Height + ScaleY(4);
    DocumentAssociationsCheckBox.Width := InstallOptionsPage.SurfaceWidth;
    DocumentAssociationsCheckBox.Height := ScaleY(20);
    DocumentAssociationsCheckBox.Checked := False;
    DocumentAssociationsCheckBox.Caption := DocumentAssociationsText;
  end;

  HintTop := VideoAssociationsCheckBox.Top + VideoAssociationsCheckBox.Height + ScaleY(4);
  if DocumentAssociationsCheckBox <> nil then
    HintTop := DocumentAssociationsCheckBox.Top + DocumentAssociationsCheckBox.Height + ScaleY(4);

  { One hint shared by all three lines - the Windows 10/11 confirmation note applies
    to every association this page writes. }
  AssociationsHintLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    AssociationsHintLabel,
    HintTop,
    AssociationsHintText,
    False
  );

  { Opt-in "SFTP server features" - the one privileged step (firewall rule) is
    only performed when this is ticked AND Setup is elevated
    (SPECIFICATION_SHARE_SERVER_OPTIN_INSTALL.md §3.5). Default OFF; skipped in
    silent/winget installs (the page is not shown, so Checked stays False). }
  ServerFeaturesTitleLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    ServerFeaturesTitleLabel,
    AssociationsHintLabel.Top + AssociationsHintLabel.Height + ScaleY(12),
    ServerFeaturesTitleText,
    True
  );

  ServerFeaturesCheckBox := TNewCheckBox.Create(WizardForm);
  ServerFeaturesCheckBox.Parent := InstallOptionsPage.Surface;
  ServerFeaturesCheckBox.Left := 0;
  ServerFeaturesCheckBox.Top := ServerFeaturesTitleLabel.Top + ServerFeaturesTitleLabel.Height + ScaleY(4);
  ServerFeaturesCheckBox.Width := InstallOptionsPage.SurfaceWidth;
  ServerFeaturesCheckBox.Height := ScaleY(20);
  ServerFeaturesCheckBox.Checked := False;
  ServerFeaturesCheckBox.Caption := ServerFeaturesCheckboxText;

  ServerFeaturesHintLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    ServerFeaturesHintLabel,
    ServerFeaturesCheckBox.Top + ServerFeaturesCheckBox.Height + ScaleY(4),
    ServerFeaturesHintText,
    False
  );

  { First under the hint, because it answers the hint: what the approval the hint
    mentions is for, and how every elevation is taken back (the install-trust page). }
  TrustLinkLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    TrustLinkLabel,
    ServerFeaturesHintLabel.Top + ServerFeaturesHintLabel.Height + ScaleY(6),
    TrustLinkText,
    False
  );
  TrustLinkLabel.Cursor := crHand;
  TrustLinkLabel.Font.Style := [fsUnderline];
  TrustLinkLabel.Font.Color := clBlue;
  TrustLinkLabel.OnClick := @OpenTrustPage;

  { Companion links for the Android side of folder sharing: the step-by-step guide
    (language-matched via ?lang=) and the Android app's own site (its per-language
    pages, same as the guide page links to in its footer). }
  ShareGuideLinkLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    ShareGuideLinkLabel,
    TrustLinkLabel.Top + TrustLinkLabel.Height + ScaleY(4),
    ShareGuideLinkText,
    False
  );
  ShareGuideLinkLabel.Cursor := crHand;
  ShareGuideLinkLabel.Font.Style := [fsUnderline];
  ShareGuideLinkLabel.Font.Color := clBlue;
  ShareGuideLinkLabel.OnClick := @OpenShareGuide;

  ShareAppLinkLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    ShareAppLinkLabel,
    ShareGuideLinkLabel.Top + ShareGuideLinkLabel.Height + ScaleY(4),
    ShareAppLinkText,
    False
  );
  ShareAppLinkLabel.Cursor := crHand;
  ShareAppLinkLabel.Font.Style := [fsUnderline];
  ShareAppLinkLabel.Font.Color := clBlue;
  ShareAppLinkLabel.OnClick := @OpenShareApp;

  { The recommended companion project used to take a heading, a paragraph and a bare
    URL at the bottom of this page - and on a 100% display the paragraph ran off the
    bottom edge, so the reader saw a truncated advertisement and no link at all. It is
    one more link among the other two now: same size, same place, nothing to scroll to. }
  CompanionSiteLinkLabel := TNewStaticText.Create(WizardForm);
  ConfigureWrappedLabel(
    CompanionSiteLinkLabel,
    ShareAppLinkLabel.Top + ShareAppLinkLabel.Height + ScaleY(4),
    CompanionSiteLinkText,
    False
  );
  CompanionSiteLinkLabel.Cursor := crHand;
  CompanionSiteLinkLabel.Font.Style := [fsUnderline];
  CompanionSiteLinkLabel.Font.Color := clBlue;
  CompanionSiteLinkLabel.OnClick := @OpenCompanionSite;

  LayoutOptionsPageLinks;
end;

{ Stops the tray-resident Companion app (FastMediaSorterCompanion.exe) AND its
  headless worker (fms-share-worker.exe) before Setup/Uninstall touch their files.
  Both are invisible to the AppMutex check above and cannot be closed by the Restart
  Manager - the Companion autostarts to the tray and never exits on a window-close,
  and the worker is windowless - so the file replace fails unless they are killed
  here. Runs the bundled helper script, which asks the worker to stop over its
  control pipe (clean SFTP + UPnP teardown), then terminates the Companion, then
  force-kills any surviving worker. Best-effort: a missing or failing script must
  never abort Setup. }
function CompanionSessionsRecordPath: String;
begin
  Result := ExpandConstant('{tmp}\fms-companion-sessions.json');
end;

function CompanionStopLogPath: String;
begin
  Result := ExpandConstant('{tmp}\fms-companion-stop.log');
end;

function CompanionRestartLogPath: String;
begin
  Result := ExpandConstant('{tmp}\fms-companion-restart.log');
end;

function ResolveCompanionHelperPath: String;
begin
  Result := ExpandConstant('{tmp}\stop-companion.ps1');
  if not FileExists(Result) then
    Result := ExpandConstant('{app}\stop-companion.ps1');
end;

procedure LogLinesFromFile(const FilePath: String);
var
  Lines: TArrayOfString;
  I: Integer;
  LineText: String;
begin
  if not FileExists(FilePath) then
    exit;
  if not LoadStringsFromFile(FilePath, Lines) then
    exit;
  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    LineText := Trim(Lines[I]);
    if LineText <> '' then
      Log(LineText);
  end;
end;

procedure StopCompanionWorkerWithRecord(const ScriptPath, AppDir, RecordPath, LogPath: String);
var
  ResultCode: Integer;
  Params: String;
begin
  if not FileExists(ScriptPath) then
    exit;
  { -AppDir names THIS installation (ticket 054 H-26): the helper then stops only
    processes started from that folder - not another account's sharing from another
    installation. Unknown, it falls back to every copy by name, as it always did. }
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath +
    '" -Action stop -AppDir "' + AppDir + '"';
  if RecordPath <> '' then
    Params := Params + ' -RecordPath "' + RecordPath + '"';
  if LogPath <> '' then
    Params := Params + ' -LogPath "' + LogPath + '"';
  Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure StopCompanionWorker(const ScriptPath, AppDir: String);
begin
  StopCompanionWorkerWithRecord(ScriptPath, AppDir, '', '');
end;

{ Stops a running live wallpaper host (FastMediaSorter_LITE.exe --wallpaper) before
  Setup replaces its files during an upgrade or reinstall (FMSWIN-1088). The host uses
  FastMediaSorterWallpaperMutex rather than the viewer's AppMutex, so Inno Setup cannot
  detect or close it automatically. Best-effort: never aborts Setup. }
var
  PrepareToInstallRan: Boolean;
  SetupCompletedSuccessfully: Boolean;
  StoppedItemsRestored: Boolean;
  WallpaperHostWasRunning: Boolean;

procedure StopWallpaperHost(const AppDir: String);
var
  ExePath: String;
  ResultCode: Integer;
begin
  if not UseModernExe then
    exit;
  if not CheckForMutexes('FastMediaSorterWallpaperMutex') then
    exit;
  WallpaperHostWasRunning := True;
  ExePath := AddBackslash(AppDir) + '{#AppExeName}';
  if not FileExists(ExePath) then
  begin
    Log('Wallpaper host mutex is active, but ' + ExePath + ' does not exist; skipping stop.');
    exit;
  end;
  Log('Stopping running live wallpaper host before replacing files.');
  if not Exec(ExePath, '--wallpaper-stop', AppDir, SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Log('Failed to launch wallpaper stop command (code ' + IntToStr(ResultCode) + ').')
  else if ResultCode <> 0 then
    Log('Wallpaper stop command exited with code ' + IntToStr(ResultCode) + '.');
end;

procedure RelaunchWallpaperHost;
var
  ExePath: String;
  ResultCode: Integer;
  Launched: Boolean;
begin
  if not WallpaperHostWasRunning then
    exit;
  WallpaperHostWasRunning := False;
  if not UseModernExe then
    exit;
  ExePath := ExpandConstant('{app}\{#AppExeName}');
  if not FileExists(ExePath) then
  begin
    Log('Live wallpaper host was not restarted: ' + ExePath + ' does not exist.');
    exit;
  end;
  Launched := False;
  try
    Launched := ShellExecAsOriginalUser('open', ExePath, '--wallpaper', ExpandConstant('{app}'), SW_HIDE, ewNoWait, ResultCode);
  except
    Log('ShellExecAsOriginalUser failed for live wallpaper host relaunch: ' + GetExceptionMessage);
  end;
  if (not Launched) and (not IsAdmin) then
    Launched := ShellExec('open', ExePath, '--wallpaper', ExpandConstant('{app}'), SW_HIDE, ewNoWait, ResultCode);
  if Launched then
    Log('Live wallpaper host started again.')
  else
    Log('Live wallpaper host could NOT be started again (code ' + IntToStr(ResultCode) + ').');
end;

procedure LogLockedFileHolders;
var
  HelperPath: String;
  LogPath: String;
  Params: String;
  ResultCode: Integer;
begin
  HelperPath := ResolveCompanionHelperPath;
  if not FileExists(HelperPath) then
    exit;
  LogPath := ExpandConstant('{tmp}\fms-lock-holders.log');
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + HelperPath +
    '" -Action diagnose-locks -AppDir "' + ExpandConstant('{app}') +
    '" -LogPath "' + LogPath + '"';
  if Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    LogLinesFromFile(LogPath);
end;

{ False when a viewer stayed open. A silent Setup stops then, with every file still the old
  one: replacing only the files nobody holds left a new Share Manager beside old libraries,
  and it crashed at every start until Windows was restarted (FMSWIN-1594). }
function CloseIdleViewerIfSilent: Boolean;
var
  HelperPath: String;
  LogPath: String;
  Params: String;
  ResultCode: Integer;
begin
  Result := True;
  if not WizardSilent then
    exit;
  HelperPath := ResolveCompanionHelperPath;
  if not FileExists(HelperPath) then
    exit;
  LogPath := ExpandConstant('{tmp}\fms-viewer-close.log');
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + HelperPath +
    '" -Action close-viewer -AppDir "' + ExpandConstant('{app}') +
    '" -LogPath "' + LogPath + '"';
  if Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    LogLinesFromFile(LogPath);
    Result := ResultCode <> 3;
  end;
end;

var
  { The Share Manager ran when Setup started (FMSWIN-0932, FMSWIN-1535): Setup ends it to
    replace its files, so Setup starts it again at the end in each recorded user session -
    in a silent or cross-session run too, or the computer stayed offline until started by hand. }
  ShareManagerMutexWasActive: Boolean;
  ShareManagerWasRunning: Boolean;
  ShareManagerRelaunched: Boolean;

{ Starts the Share Manager again, to the tray, after Setup ended it. Unelevated, in each
  user session where it ran before Setup (via stop-companion.ps1 -Action restart). }
procedure RelaunchShareManagerToTray;
var
  ResultCode: Integer;
  Exe: String;
  HelperPath: String;
  RecordPath: String;
  LogPath: String;
  Params: String;
  Launched: Boolean;
  ExecOk: Boolean;
begin
  if not ShareManagerWasRunning then
  begin
    if ShareManagerRelaunched then
      Log('Share Manager was already started by Setup.')
    else
      Log('Share Manager was not started after Setup: it was not running before Setup.');
    exit;
  end;
  Exe := ExpandConstant('{app}\FastMediaSorterCompanion.exe');
  if not FileExists(Exe) then
  begin
    Log('Share Manager was not started after Setup: ' + Exe + ' is not installed.');
    exit;
  end;

  RecordPath := CompanionSessionsRecordPath;
  LogPath := CompanionRestartLogPath;
  if FileExists(RecordPath) then
  begin
    HelperPath := ResolveCompanionHelperPath;
    if FileExists(HelperPath) then
    begin
      Params := '-NoProfile -ExecutionPolicy Bypass -File "' + HelperPath +
        '" -Action restart -AppDir "' + ExpandConstant('{app}') +
        '" -RecordPath "' + RecordPath +
        '" -LogPath "' + LogPath + '"';
      if ShareManagerRelaunched then
        Params := Params + ' -SkipCurrentSession';
      ExecOk := Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      if ExecOk then
        LogLinesFromFile(LogPath);
      if ExecOk and (ResultCode = 0) then
      begin
        ShareManagerRelaunched := True;
        exit;
      end;
      Log('Share Manager restart helper did not finish cleanly (execOk=' + IntToStr(Ord(ExecOk)) + ', code ' + IntToStr(ResultCode) + ').');
    end
    else
      Log('Share Manager restart helper was not found: ' + HelperPath);
    if ShareManagerRelaunched or (not ShareManagerMutexWasActive) then
      exit;
  end
  else if ShareManagerRelaunched then
  begin
    Log('Share Manager was already started by Setup.');
    exit;
  end;

  Launched := False;
  try
    Launched := ShellExecAsOriginalUser('open', Exe, '--tray', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ResultCode);
  except
    Log('ShellExecAsOriginalUser failed for the Share Manager relaunch: ' + GetExceptionMessage);
  end;
  if (not Launched) and (not IsAdmin) then
    Launched := ShellExec('open', Exe, '--tray', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ResultCode);
  ShareManagerRelaunched := Launched;
  if Launched then
    Log('Share Manager started again to the tray; it restores a server stopped by the update and checks its port.')
  else
    Log('Share Manager could NOT be started again after Setup (code ' + IntToStr(ResultCode) + '); sharing without the service and scheduled operations stay down until it is started.');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  RecordPath: String;
  StopLogPath: String;
begin
  Result := '';
  PrepareToInstallRan := True;
  SetupCompletedSuccessfully := False;
  StoppedItemsRestored := False;
  WallpaperHostWasRunning := False;
  ShareManagerMutexWasActive := CheckForMutexes('FastMediaSorterCompanionSingleInstanceMutex');
  ShareManagerRelaunched := False;
  RecordPath := CompanionSessionsRecordPath;
  StopLogPath := CompanionStopLogPath;
  ExtractTemporaryFile('stop-companion.ps1');
  StopCompanionWorkerWithRecord(ExpandConstant('{tmp}\stop-companion.ps1'), ExpandConstant('{app}'), RecordPath, StopLogPath);
  LogLinesFromFile(StopLogPath);
  ShareManagerWasRunning := FileExists(RecordPath) or ShareManagerMutexWasActive;
  if ShareManagerWasRunning then
    Log('Share Manager was running before Setup: Setup ended it and will start it again when done.')
  else
    Log('Share Manager was not running before Setup.');
  StopWallpaperHost(ExpandConstant('{app}'));
  if not CloseIdleViewerIfSilent then
  begin
    Log('The viewer is still open: silent Setup stops here, before any file is changed.');
    Result := CustomMessage('ViewerStillOpen');
    exit;
  end;
  if WizardSilent then
    LogLockedFileHolders;
end;

procedure CurPageChanged(CurPageID: Integer);
var
  ShareSelected: Boolean;
begin
  { A per-user (no-admin) install used to be forced to "compact" here, with every
    optional row greyed out, to match the [Files] admin gate. Both are gone - see the
    comment above the optional [Files] entries: those components install fine without
    elevation, and gating them turned every winget install into a viewer-only one.
    The components page is now the same free choice in both install modes. }

  { The "run the SFTP server after install" opt-in requires two things: the Share
    component must be installed (screen 1 - otherwise there is no worker exe to run)
    AND setup must be elevated (the firewall rule needs admin). Grey the checkbox
    and explain the relevant reason when either is missing. }
  if (InstallOptionsPage <> nil) and (CurPageID = InstallOptionsPage.ID) then
  begin
    ShareSelected := WizardIsComponentSelected('share');
    if ServerFeaturesCheckBox <> nil then
    begin
      { The component decides, not elevation: a non-elevated Setup can still turn this
        on, it just asks Windows for the firewall step at the end. }
      ServerFeaturesCheckBox.Enabled := ShareSelected;
      if not ServerFeaturesCheckBox.Enabled then
        ServerFeaturesCheckBox.Checked := False;
    end;
    if ServerFeaturesHintLabel <> nil then
    begin
      if not IsAdminInstallMode and ShareSelected then
        ServerFeaturesHintLabel.Caption := ServerFeaturesHintText + #13#10#13#10 + ServerFeaturesElevationHintText
      else if not ShareSelected then
        ServerFeaturesHintLabel.Caption := ServerFeaturesNeedsShareHintText
      else
        ServerFeaturesHintLabel.Caption := ServerFeaturesHintText;
      WizardForm.AdjustLabelHeight(ServerFeaturesHintLabel);
      { The hint just changed height - move everything below it, or the links are
        overdrawn by the paragraph. }
      LayoutOptionsPageLinks;
    end;
  end;
end;

{ PrepareToInstall stops the Server edition's service (stop-companion.ps1) so its
  worker releases the files Setup is about to replace - but nothing ever started it
  again, so every viewer update silently left a server machine not serving until the
  next reboot. Only an Automatic service is restarted: that start type IS the
  statement "this must be running", whereas a Manual/Disabled one was stopped by its
  owner and must stay stopped. Best-effort and silent - a viewer install must not
  fail over the sharing service. }
procedure RestartShareServiceIfAutomatic;
var
  ResultCode: Integer;
begin
  Exec('powershell.exe',
    '-NoProfile -ExecutionPolicy Bypass -Command "Get-Service -Name ''' + ShareServiceName +
    ''' -ErrorAction SilentlyContinue | Where-Object { $_.StartType -eq ''Automatic'' -and $_.Status -ne ''Running'' } | Start-Service -ErrorAction SilentlyContinue"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
#ifdef NoExchange
  if CurStep = ssInstall then
    CapturePreviousExchangeSelection;
#endif
  if CurStep = ssPostInstall then
    WithdrawUndisplayableImageAssociations;
  if (CurStep = ssPostInstall) and ShouldRegisterImageAssociations then
    RegisterRequestedImageAssociations;
  if (CurStep = ssPostInstall) and ShouldRegisterVideoAssociations then
    RegisterRequestedVideoAssociations;
  if (CurStep = ssPostInstall) and ShouldRegisterDocumentAssociations then
    RegisterRequestedDocumentAssociations;
  if CurStep = ssPostInstall then
    RegisterLinkFileAssociation;
  if CurStep = ssPostInstall then
    RestartShareServiceIfAutomatic;
#ifdef NoExchange
  if CurStep = ssPostInstall then
    RestorePreviousExchangeSelection;
#endif
  if (CurStep = ssPostInstall) and ShouldInstallServerFeatures then
  begin
    { The marker is the gate the non-elevated app reads, so it is written ONLY once the
      firewall rule really is in place - otherwise the feature would look enabled while
      no connection could ever reach the worker. }
    if IsAdmin or IsAdminInstallMode then
    begin
      if AddServerFirewallRule then
      begin
        WriteFirewallPreparedMarker;
        WriteServerFeaturesMarker;
      end;
    end
    else if EnableServerFeaturesElevated then
    begin
      WriteFirewallPreparedMarker;
      WriteServerFeaturesMarker;
    end
    else
      SuppressibleMsgBox(ServerFeaturesElevationFailedText, mbInformation, MB_OK, IDOK);
  end
  else if (CurStep = ssPostInstall) and ShouldPrepareServerFirewallRule then
  begin
    { Prepare only: never writes server-features.enabled, never launches Share Manager,
      and never starts the worker (canon invariant 11; REMOTE-CONTROL 0.29 rule 34). }
    if AddServerFirewallRule then
    begin
      WriteFirewallPreparedMarker;
      Log('Prepared program-scoped firewall rule for fms-share-worker.exe; listening port remains off until linked or explicitly enabled.');
    end
    else
      Log('WARNING: could not prepare program-scoped firewall rule for fms-share-worker.exe; personal mode will fall back to exchange relay.');
  end;
  { Launch the Share Manager once the install is fully done (after the Finished
    page), so the user lands in the UI to pick a folder and start the server -
    the "run it right after installation" opt-in. Guarded to interactive installs
    (silent/winget never show the page, so ShouldInstallServerFeatures is False). }
  if (CurStep = ssDone) and ShouldInstallServerFeatures and (not WizardSilent) then
    ShareManagerRelaunched := LaunchShareManager;
  { Whatever ran before Setup runs again, interactive or silent (FMSWIN-0932). }
  if CurStep = ssDone then
  begin
    SetupCompletedSuccessfully := True;
    RelaunchShareManagerToTray;
    RelaunchWallpaperHost;
    StoppedItemsRestored := True;
  end;
end;

{ If Setup was aborted or rolled back after PrepareToInstall stopped Share Manager,
  the service, or the wallpaper host, log any file holders and restart everything
  that was stopped (FMSWIN-1594). }
procedure DeinitializeSetup;
begin
  if PrepareToInstallRan and (not SetupCompletedSuccessfully) and (not StoppedItemsRestored) then
  begin
    StoppedItemsRestored := True;
    Log('Setup ended before completion (aborted or rolled back); recording file holders and restarting everything Setup stopped.');
    LogLockedFileHolders;
    RestartShareServiceIfAutomatic;
    RelaunchShareManagerToTray;
    RelaunchWallpaperHost;
  end;
end;

{ Always-on hosting outlives the app on purpose - the service runs its own staged copy
  of the worker from %ProgramData% - so uninstalling the viewer would otherwise leave a
  listening SFTP server behind with nothing left on the machine to manage it. Offer to
  take the role away in the same breath. Only OUR registration (see ShareServiceIsAppOwned):
  the separate Server edition has its own uninstaller and is none of this one's business. }
procedure OfferShareServiceRemoval;
var
  ResultCode: Integer;
  ScriptPath: String;
  Params: String;
begin
  if not ShareServiceIsAppOwned then
    exit;
  ScriptPath := ExpandConstant('{app}\install-share-service.ps1');
  if not FileExists(ScriptPath) then
    exit;
  { A silent uninstall must never raise a UAC prompt, so the role is left in place -
    the safe half: it keeps serving exactly what was explicitly published, and the
    Share Manager (or a reinstall) can still remove it. }
  if UninstallSilent then
    exit;
  if SuppressibleMsgBox(ShareServiceRemovalPromptText, mbConfirmation, MB_YESNO, IDYES) <> IDYES then
    exit;

  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath + '"' +
            ' -Action remove' +
            ' -ExePath "' + ExpandConstant('{app}\companion\fms-share-worker.exe') + '"' +
            ' -DataDir "' + MachineShareDataDir + '"' +
            ' -UserDataDir "' + ExpandConstant('{localappdata}\FastMediaSorterCompanion') + '"';
  ShellExec('runas', 'powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure RemoveExplorerContextMenu;
var
  Subkeys: TArrayOfString;
  I: Integer;
begin
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\shell\FastMediaSorter.ExplorerMenu');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\Background\shell\FastMediaSorter.ExplorerMenu');
  if RegGetSubkeyNames(HKCU, 'Software\Classes\SystemFileAssociations', Subkeys) then
  begin
    for I := 0 to GetArrayLength(Subkeys) - 1 do
      RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\SystemFileAssociations\' + Subkeys[I] + '\shell\FastMediaSorter.ExplorerMenu');
  end;
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\FastMediaSorter.ExplorerMenu');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  { stop-companion.ps1 (below) stops the sharing service unconditionally so no worker
    holds a file of ours - including when the user just chose to KEEP an always-on role,
    and including the separate Server edition's service, which runs from its own folder
    and is none of this uninstaller's business. Either way the service would then stay
    down until the next reboot and paired phones lose the share. Mirror the install
    path: once our files are gone, start it again if its start type says it must run
    (a removed service is simply not found). }
  if CurUninstallStep = usPostUninstall then
  begin
    RestartShareServiceIfAutomatic;
    exit;
  end;
  if CurUninstallStep <> usUninstall then
    exit;

  { Before the files go: the service holds its own copy, but the roots ACL ledger and
    the firewall rule are removed by the same helper call. }
  OfferShareServiceRemoval;
  StopCompanionWorker(ExpandConstant('{app}\stop-companion.ps1'), ExpandConstant('{app}'));

  { Remove the SFTP firewall rule this app may have added (no-op if absent). The
    consent marker is removed by the [UninstallDelete] entry. }
  RemoveServerFirewallRule;
#ifndef NoExchange
  { Likewise the Media Exchange Server's rule, when that component was installed. }
  RemoveExchangeFirewallRule;
#endif

  RemoveImageAssociation('.jpg', 'FastMediaSorter.jpg');
  RemoveImageAssociation('.jpeg', 'FastMediaSorter.jpeg');
  RemoveImageAssociation('.gif', 'FastMediaSorter.gif');
  RemoveImageAssociation('.png', 'FastMediaSorter.png');
  RemoveImageAssociation('.bmp', 'FastMediaSorter.bmp');
  RemoveImageAssociation('.tif', 'FastMediaSorter.tif');
  RemoveImageAssociation('.tiff', 'FastMediaSorter.tiff');
  RemoveImageAssociation('.ico', 'FastMediaSorter.ico');
  RemoveImageAssociation('.wmf', 'FastMediaSorter.wmf');
  RemoveImageAssociation('.emf', 'FastMediaSorter.emf');
  RemoveImageAssociation('.exif', 'FastMediaSorter.exif');
  RemoveImageAssociation('.webp', 'FastMediaSorter.webp');
  RemoveImageAssociation('.heic', 'FastMediaSorter.heic');
  RemoveImageAssociation('.heif', 'FastMediaSorter.heif');
  RemoveImageAssociation('.avif', 'FastMediaSorter.avif');
  RemoveImageAssociation('.jxl', 'FastMediaSorter.jxl');
  { No longer registered (see WithdrawUndisplayableImageAssociations), but an older
    version of this installer did - an uninstall straight from one must clean it. }
  RemoveImageAssociation('.svg', 'FastMediaSorter.svg');

  { The video/audio formats the viewer's Settings -> "default video player" button
    claims at run time (Main_Form.FileAssociation.vb AssociateAllVideoFormatsWithThisApp,
    the video_File_Extensions list in Main_Form.vb) - and, since FMSWIN-0635, also this
    installer's video option writes (the same ProgIDs, the same 18 extensions), so an
    uninstall must take back what either of them wrote: .mp4 and friends kept pointing
    at a ProgID whose command is the deleted exe. Keep this list in step with
    video_File_Extensions. }
  RemoveImageAssociation('.webm', 'FastMediaSorter.webm');
  RemoveImageAssociation('.ogg', 'FastMediaSorter.ogg');
  RemoveImageAssociation('.3g2', 'FastMediaSorter.3g2');
  RemoveImageAssociation('.mkv', 'FastMediaSorter.mkv');
  RemoveImageAssociation('.3gp', 'FastMediaSorter.3gp');
  RemoveImageAssociation('.mp4', 'FastMediaSorter.mp4');
  RemoveImageAssociation('.m4v', 'FastMediaSorter.m4v');
  RemoveImageAssociation('.m4a', 'FastMediaSorter.m4a');
  RemoveImageAssociation('.mov', 'FastMediaSorter.mov');
  RemoveImageAssociation('.mp3', 'FastMediaSorter.mp3');
  RemoveImageAssociation('.avi', 'FastMediaSorter.avi');
  RemoveImageAssociation('.wmv', 'FastMediaSorter.wmv');
  RemoveImageAssociation('.asf', 'FastMediaSorter.asf');
  RemoveImageAssociation('.mpg', 'FastMediaSorter.mpg');
  RemoveImageAssociation('.mpeg', 'FastMediaSorter.mpeg');
  RemoveImageAssociation('.flv', 'FastMediaSorter.flv');
  RemoveImageAssociation('.wav', 'FastMediaSorter.wav');
  RemoveImageAssociation('.wma', 'FastMediaSorter.wma');

  { The documents option's two formats (FMSWIN-0635). Registered only by this
    installer's documents checkbox, and only on machines where the x64 mainline runs -
    the same ProgID rule as above: the extension's default is cleared only while it
    still names our ProgID. }
  RemoveImageAssociation('.pdf', 'FastMediaSorter.pdf');
  RemoveImageAssociation('.epub', 'FastMediaSorter.epub');

  { Live-broadcast descriptors (spec 023): the installer never registers .fmsbcast - the viewer's Settings does, by an
    explicit act - but what that act wrote must not outlive the program. Same rule as above: the extension's default is
    cleared only while it still names our ProgID, and the Open-with entry and the ProgID go. }
  RemoveImageAssociation('.fmsbcast', 'FastMediaSorter.LiveBroadcast');

  { The one-time device link file (FMSWIN-1489), by the same ProgID rule. }
  RemoveImageAssociation('.fmslink', 'FastMediaSorter.fmslink');

  { Both names: which one was registered depends on the OS this was installed on. }
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Applications\{#AppExeName}');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Applications\{#AppExeNameX86}');
  RemoveExplorerContextMenu;

  RemoveShareManagerAutostart;
end;
