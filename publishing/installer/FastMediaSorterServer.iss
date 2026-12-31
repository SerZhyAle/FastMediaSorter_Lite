; Fast Media Sorter & Sharing: Folder Share Server - Inno Setup script (the SERVER edition)
; Built by CI / scripts\Build-ServerInstaller.ps1; invoke with:
;   ISCC.exe /DVersion=<x.y.z.w> /DSourceDir=<staged-tree> /O<output-dir> FastMediaSorterServer.iss
;
; See docs/specifications/done/SPECIFICATION_SHARE_SYSTEM_SERVICE.md.
;
; What this is, in one paragraph: the SAME Share Manager and the SAME Go worker as the
; User edition, hosted by the Windows SCM instead of by an interactive session, so the
; selected folders stay reachable from boot with nobody signed in. It is a packaging
; and host-mode distinction - not a fork: one SFTP implementation, one IPC schema, one
; .fmscfg format, one Android reconnect contract, one persistent identity.
;
; Why it is a SEPARATE script rather than a flag on FastMediaSorter.iss: it is a
; different product entry (its own AppId, ARP name, directory and winget package), it
; is always elevated and its wizard asks different questions. The server leads and the
; viewer is an optional component that stays unticked (ticket 132) - but the SET of
; capabilities on offer is the User installer's: the viewer, its VLC codecs, PDFium and OCR
; models, the Share Manager and FileDO, each through an optional item (L0307). What differs
; is the default selection, never what is available. The one thing the
; two installers MUST agree on lives in neither of them: the frozen service name and
; the on-disk state format, both owned by the worker.

#ifndef Version
  #define Version "0.0.0.0"
#endif

#ifndef SourceDir
  #error SourceDir must be defined (path to the staged build output)
#endif

; The wording of the offline support payloads, shared with the User setup (L0307). The packagers
; pass /DNoOcrModels when the PAIR was built without OCR models and /DOcrBest when the best models
; are bundled too (scripts\lib\InstallerPayloadSelection.ps1, from the User stage's payload manifest).
#include "OfflineSupportText.isi"

; The OPTIONAL viewer component (ticket 132, Q132-1): the server leads and the viewer rides
; along, unchecked. Its payload is staged under <SourceDir>\viewer\ by
; scripts\Stage-ServerViewerPayload.ps1 - the same files the User installer's `core` installs
; (both viewer exes and their libraries) - and its offline support under
; <SourceDir>\viewer-support\ (libvlc\, pdfium.dll, tessdata\, tessdata-best\): the same
; trees the User installer's codecs, pdf and ocr items install. A stage without them fails
; compilation instead of silently omitting a component.
#if FileExists(AddBackslash(SourceDir) + "viewer\FastMediaSorter_LITE.exe")
  #define HaveViewer
#else
  #error The same-version User viewer stage is required; run the User installer packager first.
#endif
#if !FileExists(AddBackslash(SourceDir) + "viewer-support\libvlc\win-x64\libvlc.dll")
  #error The viewer's VLC codecs are missing from the stage (viewer-support\libvlc); the Server stage must be derived from the same-version User stage by scripts\Stage-ServerViewerPayload.ps1.
#endif
#if !FileExists(AddBackslash(SourceDir) + "viewer-support\pdfium.dll")
  #error The viewer's PDFium is missing from the stage (viewer-support\pdfium.dll); the Server stage must be derived from the same-version User stage by scripts\Stage-ServerViewerPayload.ps1.
#endif
#if !DirExists(AddBackslash(SourceDir) + "dotnet\host\fxr") || !DirExists(AddBackslash(SourceDir) + "dotnet\shared\Microsoft.NETCore.App") || !DirExists(AddBackslash(SourceDir) + "dotnet\shared\Microsoft.WindowsDesktop.App")
  #error The shared .NET 10 runtime (dotnet\) is missing from the Server stage; run scripts\Stage-ServerSharePayload.ps1 from the same-version User stage.
#endif
#if !FileExists(AddBackslash(SourceDir) + "app\FastMediaSorterCompanion.dll")
  #error The Share Manager managed payload (app\FastMediaSorterCompanion.dll) is missing from the Server stage.
#endif
#if DirExists(AddBackslash(SourceDir) + "viewer\dotnet")
  #error The Server viewer stage carries a duplicate viewer\dotnet\ folder; the viewer must reuse the root shared dotnet\ runtime.
#endif
; The rows of the viewer's support items in [Components] (codecs, pdf and, unless /DNoOcrModels, ocr):
; InitializeWizard disables them together with the viewer row when a User edition is installed.
#ifdef NoOcrModels
  #define ViewerSupportRows 2
#else
  #define ViewerSupportRows 3
#endif

; The wizard name of this edition (docs/guides/PRODUCT_NAMING.md section 1, "Server
; edition"). A plain "&" is right in the [Setup] directives and message boxes; a wizard
; label would need it doubled (this script builds none).
#define AppName       "Fast Media Sorter & Sharing: Folder Share Server"
; The name of the SHORTCUTS. A shortcut is a file and a colon is not a legal file-name
; character, so the component comes first and the product follows as the suffix, the
; same pattern as the Share Manager's ("Share Manager - Fast Media Sorter & Sharing").
#define AppShortcutName "Folder Share Server - Fast Media Sorter & Sharing"
; The name of the User edition, for the messages that speak about it.
#define UserEditionName "Fast Media Sorter & Sharing for Windows"
; ARP DisplayName - FROZEN, and spelled out on purpose instead of following AppName: the
; installed copies already carry this exact string and winget correlates on it. NOT the
; User edition's frozen ARP name either: the two must correlate to two DIFFERENT winget
; packages, and a shared DisplayName would make "winget upgrade" hand a machine the
; wrong edition.
#define AppNameArp    "Fast Media Sorter Folder Share Server"
; Start-menu GROUP - deliberately NOT {#AppName}: both editions live under ONE product
; folder in the Start menu, so this must stay byte-identical to the User edition's
; DefaultGroupName in FastMediaSorter.iss (its {#AppName}). The two installers write
; into the same group without touching each other's shortcuts - Inno removes only the
; entries it created, and the emptied folder goes with whichever uninstaller runs last.
; This is a shortcut-placement name only, NOT an identity anchor: AppId, the ARP
; DisplayName and the winget package stay distinct per edition.
#define AppGroupName  "Fast Media Sorter & Sharing for Windows"
; The optional viewer's shortcut. NOT {#AppGroupName}: that is the User edition's own
; shortcut name in the same shared group, and two different targets must never overwrite
; each other's entry. Component first, product as suffix - the Share Manager's pattern.
#define ViewerShortcutName "Viewer - Fast Media Sorter & Sharing"
#define ViewerExe     "FastMediaSorter_LITE.exe"
; The exchange server's name (docs/guides/PRODUCT_NAMING.md section 1; src/ProductNames.vb
; ExchangeServer): never shortened, not translated, Latin in every setup language.
#define ExchangeServerName "Media Exchange Server"
; THE SHIPPING GATE (specification 133 section 8, ticket 141): the packagers pass /DNoExchange
; unless -IncludeExchange / INCLUDE_EXCHANGE opened it. The `exchange` component, the
; `exchangeservice` task, their [Files], messages and code then compile out (#ifndef NoExchange).
#define AppPublisher  "SerZhyAle"
#define CompanionExe  "FastMediaSorterCompanion.exe"
#define WorkerExe     "fms-share-worker.exe"
#define AppURL        "https://github.com/SerZhyAle/FastMediaSorter_Lite"

[Setup]
; Distinct from the User edition's {{7371E7F1-...}: the two are separate ARP entries and
; separate upgrade lines. NEVER reuse the other one - a shared AppId would let either
; installer silently uninstall the other.
AppId={{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}
AppName={#AppName}
AppVersion={#Version}
AppVerName={#AppName} {#Version}
UninstallDisplayName={#AppNameArp} {#Version}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\FastMediaSorter_Server
DefaultGroupName={#AppGroupName}
DisableProgramGroupPage=yes
; MUST stay "no" while the page above is disabled. Inno's default is to reuse the group
; name a PREVIOUS install of this AppId recorded, and DefaultGroupName is then only a
; fallback nobody reaches - so up to 26.9.1 the move into the shared product folder
; never happened on an upgrade: the [InstallDelete] below removed the old standalone
; folder and Inno recreated the shortcuts straight back into it, because that name was
; still what "Inno Setup: Icon Group" said. The group is not a user choice here (the
; page is off), so there is nothing to remember and this directive is what makes
; DefaultGroupName mean what it says.
UsePreviousGroup=no
LicenseFile={#SourceDir}\LICENSE
OutputBaseFilename=FastMediaSorter-{#Version}-windows-x64-server-setup
; This .iss lives at <repo>\publishing\installer, so the repo-root assets tree is two levels up.
SetupIconFile=..\..\assets\identity\out\server.ico
UninstallDisplayIcon={app}\server-edition.ico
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
; ALWAYS elevated, with no per-user override offered: a Windows service, a machine
; state directory with its own ACL, folder ACL grants and a firewall rule are all
; machine-scope. There is no meaningful "just for me" variant of this product, and
; offering one would only produce an install that cannot do its job.
PrivilegesRequired=admin
; The Share Manager and the worker are .NET 10 x64 / a 64-bit Go binary, and a service
; that survives logoff is the whole point - so the Windows 7/8.1 floor the User
; installer keeps (for its 32-bit viewer) does not apply here.
MinVersion=10.0.14393
; Setup replaces the Companion exe, so a running instance must be gone first - and
; that is done by stop-companion.ps1 from PrepareToInstall (service through the SCM
; first, then the tray app, then any surviving worker). Deliberately NO AppMutex on
; FastMediaSorterCompanionSingleInstanceMutex: Inno checks it at startup, BEFORE
; PrepareToInstall ever runs, and the Share Manager sits in the tray from logon, so it
; is practically always held. Interactively that is a pointless "close it" prompt the
; user cannot satisfy (a window-close only returns it to the tray); silently -
; /SUPPRESSMSGBOXES, i.e. winget and reinstall-server.ps1 - the prompt is answered
; Cancel and every upgrade aborts with exit code 1 before touching a file.
; Silent updates should not automatically restart closed apps via RM because Setup
; restores Share Manager explicitly in recorded sessions and logs file holders (FMSWIN-1594).
RestartApplications=no
VersionInfoVersion={#Version}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#Version}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[Tasks]
Name: "openmanager"; Description: "{cm:OpenManagerTask}"
#ifndef NoExchange
; The Media Exchange Server as a Windows service is its OWN choice, unticked: the component alone
; only lays the files down (like the User edition), and nothing is registered, started or allowed
; through the firewall unless this box is ticked (or /TASKS=exchangeservice is passed). Offered
; only with the component (Components: exchange).
Name: "exchangeservice"; Description: "{cm:ExchangeServiceTask}"; Components: exchange; Flags: unchecked
#endif

[CustomMessages]
english.ViewerStillOpen=Fast Media Sorter is open and busy. Close it, then start the update again. Nothing was changed.
russian.ViewerStillOpen=Fast Media Sorter открыт и занят. Закройте его и запустите обновление ещё раз. Ничего не изменено.
ukrainian.ViewerStillOpen=Fast Media Sorter відкрито й він зайнятий. Закрийте його й запустіть оновлення ще раз. Нічого не змінено.
english.OpenFileDoCommander=Explore FileDO Commander, a two-panel file manager
russian.OpenFileDoCommander=Открыть страницу двухпанельного файлового менеджера FileDO Commander
ukrainian.OpenFileDoCommander=Відкрити сторінку двопанельного файлового менеджера FileDO Commander
; Role order (ticket 132 section 3.3): the server leads and is the only required part; the
; two secondary roles are one-line, optional, and say they are off until chosen.
english.CompServer=Folder Share Server - Share Manager, SFTP worker and the Windows service (required); scheduled file operations come with it and are run by the Share Manager in your signed-in session or by its own optional service, never by the server's service
russian.CompServer=Сервер раздачи папок - Менеджер общего доступа, SFTP-воркер и служба Windows (обязательно); файловые операции по расписанию входят в него и выполняются менеджером в вашем сеансе или его отдельной необязательной службой, но не службой сервера
ukrainian.CompServer=Сервер роздачі тек - Менеджер спільного доступу, SFTP-воркер і служба Windows (обов’язково); файлові операції за розкладом входять до нього і виконуються менеджером у вашому сеансі або його окремою необов’язковою службою, але не службою сервера
english.CompFileDO=FileDO virtual disk host - optional extra (disk sharing stays off until you enable it)
russian.CompFileDO=Хост виртуальных дисков FileDO - необязательное дополнение (общий доступ к дискам включается отдельно)
ukrainian.CompFileDO=Хост віртуальних дисків FileDO - необов’язкове доповнення (спільний доступ до дисків вмикається окремо)
english.CompViewer=Media and file manager - optional extra, not installed unless ticked (ticking it also ticks its offline items below: {#SupportListEn})
russian.CompViewer=Медиа- и файловый менеджер - необязательное дополнение, не ставится, пока вы его не отметите (вместе с ним отмечаются его оффлайн-пункты ниже: {#SupportListRu})
ukrainian.CompViewer=Медіа- та файловий менеджер - необов’язкове доповнення, не ставиться, доки ви його не позначите (разом із ним позначаються його офлайн-пункти нижче: {#SupportListUk})
english.CompViewerCodecs=Video codecs (VLC) - offline playback of AVI, MKV, VP9 and other formats
russian.CompViewerCodecs=Видео-кодеки (VLC) - оффлайн-воспроизведение AVI, MKV, VP9 и других форматов
ukrainian.CompViewerCodecs=Відео-кодеки (VLC) - офлайн-відтворення AVI, MKV, VP9 та інших форматів
english.CompViewerPdf=PDF preview (PDFium, 5 MB) - pages and OCR inside the media and file manager
russian.CompViewerPdf=Просмотр PDF (PDFium, 5 МБ) - страницы и OCR в медиа- и файловом менеджере
ukrainian.CompViewerPdf=Перегляд PDF (PDFium, 5 МБ) - сторінки та OCR у медіа- та файловому менеджері
#ifndef NoOcrModels
english.CompViewerOcr=OCR & translation models - offline on-image text recognition
russian.CompViewerOcr=Модели OCR и перевода - распознавание текста на изображении без интернета
ukrainian.CompViewerOcr=Моделі OCR та перекладу - розпізнавання тексту на зображенні без інтернету
#endif
#ifndef NoExchange
english.CompExchange={#ExchangeServerName} - optional extra: a server you run yourself, through which your devices reach each other (not installed unless ticked; the Windows service is a separate choice on the tasks page)
russian.CompExchange={#ExchangeServerName} - необязательное дополнение: сервер, который вы запускаете сами и через который ваши устройства связываются друг с другом (не ставится, пока вы его не отметите; служба Windows - отдельный выбор на странице задач)
ukrainian.CompExchange={#ExchangeServerName} - необов’язкове доповнення: сервер, який ви запускаєте самі і через який ваші пристрої зв’язуються між собою (не ставиться, доки ви його не позначите; служба Windows - окремий вибір на сторінці завдань)
english.ExchangeServiceTask=Run the {#ExchangeServerName} as a Windows service (starts at boot; adds one program-scoped firewall rule)
russian.ExchangeServiceTask=Запускать {#ExchangeServerName} как службу Windows (стартует при загрузке; добавляет одно правило брандмауэра для этой программы)
ukrainian.ExchangeServiceTask=Запускати {#ExchangeServerName} як службу Windows (стартує під час завантаження; додає одне правило брандмауера для цієї програми)
english.CollectStateIcon=Collect host state for support
russian.CollectStateIcon=Собрать состояние сервера для поддержки
ukrainian.CollectStateIcon=Зібрати стан сервера для підтримки
#endif
english.ViewerBlockedSuffix=- not offered here: the User edition is already installed
russian.ViewerBlockedSuffix=- здесь не предлагается: пользовательская редакция уже установлена
ukrainian.ViewerBlockedSuffix=- тут не пропонується: користувацьку редакцію вже встановлено
english.TypeServerCustom=Server - choose the optional extras
russian.TypeServerCustom=Сервер - выберите необязательные дополнения
ukrainian.TypeServerCustom=Сервер - виберіть необов’язкові доповнення
english.OpenManagerTask=Open the Share Manager after installation to choose the folders to publish
russian.OpenManagerTask=Открыть Менеджер общего доступа после установки, чтобы выбрать публикуемые папки
ukrainian.OpenManagerTask=Відкрити Менеджер спільного доступу після встановлення, щоб вибрати публіковані теки

; The wizard's first screen and the components page lead with the server role and name the
; two secondary roles once, as optional and off until chosen. [name/ver] is Inno's own token.
[Messages]
english.WelcomeLabel2=This will install [name/ver] on your computer.%n%nThe server leads: it publishes the folders you choose over SFTP from boot, with nobody signed in, and it shares nothing until you choose folders. The next page offers two optional extras: FileDO virtual disk hosting (ticked - clear it if you do not need it) and the media and file manager (unticked - tick it to add it, with its offline {#SupportListEn}).{#SupportNoteEn}%n%nIt is recommended that you close all other applications before continuing.
russian.WelcomeLabel2=Это установит [name/ver] на ваш компьютер.%n%nГлавная роль здесь у сервера: он раздаёт выбранные вами папки по SFTP с загрузки Windows, когда никто не вошёл в систему, и ничего не раздаёт, пока вы не выберете папки. На следующей странице два необязательных дополнения: хостинг виртуальных дисков FileDO (отмечено - снимите галочку, если он не нужен) и медиа- и файловый менеджер (не отмечено - отметьте, чтобы добавить вместе с его оффлайн-пунктами: {#SupportListRu}).{#SupportNoteRu}%n%nРекомендуется закрыть все остальные приложения перед продолжением.
ukrainian.WelcomeLabel2=Це встановить [name/ver] на ваш комп’ютер.%n%nГоловна роль тут у сервера: він роздає вибрані вами теки по SFTP із завантаження Windows, коли ніхто не ввійшов у систему, і нічого не роздає, доки ви не виберете теки. На наступній сторінці два необов’язкові доповнення: хостинг віртуальних дисків FileDO (позначено - зніміть позначку, якщо він не потрібен) і медіа- та файловий менеджер (не позначено - позначте, щоб додати разом із його офлайн-пунктами: {#SupportListUk}).{#SupportNoteUk}%n%nРекомендовано закрити всі інші програми перед продовженням.
english.SelectComponentsLabel2=The Folder Share Server is always installed. FileDO virtual disk hosting (ticked) and the media and file manager (unticked, with its offline {#SupportListEn} as items below it) are optional extras; sharing stays off until you choose folders.{#SupportNoteEn} Click Next when you are ready to continue.
russian.SelectComponentsLabel2=Сервер раздачи папок устанавливается всегда. Хостинг виртуальных дисков FileDO (отмечен) и медиа- и файловый менеджер (не отмечен, его оффлайн-пункты - {#SupportListRu} - стоят ниже) - необязательные дополнения; раздача остаётся выключенной, пока вы не выберете папки.{#SupportNoteRu} Нажмите "Далее", когда будете готовы продолжить.
ukrainian.SelectComponentsLabel2=Сервер роздачі тек встановлюється завжди. Хостинг віртуальних дисків FileDO (позначено) і медіа- та файловий менеджер (не позначено, його офлайн-пункти - {#SupportListUk} - стоять нижче) - необов’язкові доповнення; роздача лишається вимкненою, доки ви не виберете теки.{#SupportNoteUk} Натисніть "Далі", коли будете готові продовжити.

[Types]
Name: "custom"; Description: "{cm:TypeServerCustom}"; Flags: iscustom

[Components]
; Types: custom - a custom-only list starts with the component ticked (a component with no
; Types starts unticked, and the service then reports "bundled FileDO is missing"). The user can
; still untick it; sharing disks stays off until enabled either way.
; "server" is the package itself: fixed, first, and its files carry no Components clause (they
; are always installed), so the entry exists to lead the page and say what the package IS.
; "viewer" has NO Types on purpose: a component without one starts unticked, which is the whole
; rule of the secondary role - the default payload of this package stays exactly the server's,
; and a silent install (winget) never gets a viewer it did not ask for (/COMPONENTS=viewer does).
Name: "server"; Description: "{cm:CompServer}"; Types: custom; Flags: fixed
Name: "filedo"; Description: "{cm:CompFileDO}"; Types: custom
#ifdef HaveViewer
Name: "viewer"; Description: "{cm:CompViewer}"
; The viewer's offline support (L0307): the SAME items the User installer offers (codecs, pdf, ocr),
; as children of the viewer, so one tick on the viewer brings the support payloads this setup carries
; and each can be cleared on its own. No Types, like the viewer: they start unticked, and the default
; payload of this package stays exactly the server's. They sit right after the viewer on purpose -
; InitializeWizard addresses the rows by index (viewer = 2, its support items follow).
Name: "viewer\codecs"; Description: "{cm:CompViewerCodecs}"
Name: "viewer\pdf"; Description: "{cm:CompViewerPdf}"
#ifndef NoOcrModels
Name: "viewer\ocr"; Description: "{cm:CompViewerOcr}"
#endif
#endif
#ifndef NoExchange
; Same rule as the viewer: NO Types, so it starts unticked and the default payload of this package
; stays exactly the server's. It is listed AFTER the viewer and its support items on purpose -
; InitializeWizard addresses those rows by index. dontinheritcheck: not a child of anything.
Name: "exchange"; Description: "{cm:CompExchange}"; Flags: dontinheritcheck
#endif

[Files]
; The Share Manager (using the shared .NET 10 runtime in dotnet\) + the headless Go worker. The viewer, with its
; offline codecs, PDF preview and OCR models, is carried as optional components below
; (unticked by default): this package's job is an always-on file share on a machine that may
; well have no interactive user at all.
Source: "{#SourceDir}\{#CompanionExe}"; DestDir: "{app}"; Flags: ignoreversion restartreplace
; The native image library the Share Manager loads from beside itself (FMSWIN-1268): it has LGPL parts, so it is a
; separate file the user can replace. The optional viewer below lays down the same file.
Source: "{#SourceDir}\Magick.Native-Q8-x64.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace
; Shared private .NET 10 runtime and Share Manager managed files (FMSWIN-1526/1570): always installed
; so the Share Manager runs standalone without viewer, and reused by viewer when selected.
Source: "{#SourceDir}\dotnet\*"; DestDir: "{app}\dotnet"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace
Source: "{#SourceDir}\app\*"; DestDir: "{app}\app"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace
Source: "..\..\assets\identity\out\server.ico"; DestDir: "{app}"; DestName: "server-edition.ico"; Flags: ignoreversion
Source: "{#SourceDir}\companion\*"; DestDir: "{app}\companion"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace
Source: "{#SourceDir}\filedo\*"; DestDir: "{app}\filedo"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: filedo
#ifdef HaveViewer
; The OPTIONAL viewer (unticked by default, ticket 132): the mainline exe and the libraries it
; loads, laid down NEXT TO the Share Manager exactly as the User edition lays them down - the
; viewer's "Share this folder" finds FastMediaSorterCompanion.exe beside itself.
Source: "{#SourceDir}\viewer\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: viewer
; The viewer's offline support, laid down exactly as the User edition's codecs, pdf and ocr items do
; (L0307). Staged under viewer-support\ by scripts\Stage-ServerViewerPayload.ps1 from the same-version User
; stage. No skipifsourcedoesntexist: a setup that offers an item carries it, and a missing payload fails
; the compile. The OCR models are an explicit choice of the pair (/DNoOcrModels), never a silent omission.
Source: "{#SourceDir}\viewer-support\libvlc\*"; DestDir: "{app}\libvlc"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: viewer\codecs
Source: "{#SourceDir}\viewer-support\pdfium.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace; Components: viewer\pdf
#ifndef NoOcrModels
Source: "{#SourceDir}\viewer-support\tessdata\*"; DestDir: "{app}\tessdata"; Flags: recursesubdirs createallsubdirs ignoreversion; Components: viewer\ocr
#ifdef OcrBest
Source: "{#SourceDir}\viewer-support\tessdata-best\*"; DestDir: "{app}\tessdata-best"; Flags: recursesubdirs createallsubdirs ignoreversion; Components: viewer\ocr
#endif
#endif
#endif
#ifndef NoExchange
; The Media Exchange Server tree (exe, .sha256, the two helpers, README.txt). Without
; skipifsourcedoesntexist: a setup that claims the component carries it. The service helper
; stages the exe into ProgramData at registration; the firewall helper is run by the Share Manager.
Source: "{#SourceDir}\exchange\*"; DestDir: "{app}\exchange"; Flags: recursesubdirs createallsubdirs ignoreversion restartreplace; Components: exchange
; The offline state collector (ticket 182 L-9): read-only, works when the Share Manager does not start
; and no mail client exists. Gated with the exchange tree, so a gate-shut build carries nothing new.
Source: "collect-host-state.ps1"; DestDir: "{app}"; Flags: ignoreversion
#endif
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourceDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
; The worker statically links a dozen Go packages (SFTP, ed25519, mDNS, UPnP/NAT-PMP);
; their notices ship WITH the package, not only in the repository.
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

; The elevated management helper - the ONE place that registers, repairs, starts,
; stops, removes and migrates the service. Both as an installed file (the Share
; Manager's Hosting console runs it later) and as a temp extract (Setup itself runs it
; before {app} is populated on a repair path).
Source: "install-share-service.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "install-share-service.ps1"; DestDir: "{tmp}"; Flags: dontcopy
; Stops the service, the Companion and the worker before files are replaced.
Source: "stop-companion.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "stop-companion.ps1"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Up to and including 26.8.15 this edition owned a Start-menu group of its own, named
; after the product. Inno never removes shortcuts it created in a previous install, so
; an upgrade would leave that folder standing next to the shared one with a stale copy
; of both entries. It only ever held this product's own shortcuts, and it is always
; {commonprograms} here (PrivilegesRequired=admin), so removing it outright is safe.
; Harmless on a fresh install, where the folder does not exist.
Type: filesandordirs; Name: "{commonprograms}\Fast Media Sorter Folder Share Server"
; The shared group followed the User edition's rename: it used to be "Fast Media Sorter
; for Windows" and is now the current AppGroupName. Remove only THIS edition's own
; entries from the old folder (the shortcut under its former name, the uninstall
; shortcut in each setup language, the former desktop shortcut) and then the folder if
; it is empty - never the folder outright, because a User edition upgraded earlier or
; later may still keep its own shortcuts in it until its installer clears them.
Type: files; Name: "{commonprograms}\Fast Media Sorter for Windows\Fast Media Sorter Folder Share Server.lnk"
Type: files; Name: "{commonprograms}\Fast Media Sorter for Windows\* Fast Media Sorter Folder Share Server.lnk"
Type: dirifempty; Name: "{commonprograms}\Fast Media Sorter for Windows"
; The desktop shortcut under its former name: Inno never removes a shortcut that an
; earlier install created under a name this one no longer writes.
Type: files; Name: "{autodesktop}\Fast Media Sorter Folder Share Server.lnk"

; The uninstall shortcut is named in the language the install ran in ("Uninstall .." /
; "Удалить .." / "Видалити .."), and Inno leaves the previous language's copy behind when
; that changes - so a machine reinstalled in two languages ends up with two of them. The
; leading space is deliberate: it matches only the "<verb> <AppName>.lnk" forms and never
; "{#AppShortcutName}.lnk" itself, so the product's own shortcut is not deleted and recreated
; (which would break a taskbar pin resolving through it). [InstallDelete] runs before
; [Icons], so the current language's copy is written back immediately.
Type: files; Name: "{group}\* {#AppShortcutName}.lnk"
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

; SIBLING-INVOCATION 0.1 rule 1 (FMSWIN-0907): one per-user install record per program, removed by the
; uninstaller. ManifestVersion is the program's APP-COMMANDS cliVersion; keep these two defines equal to
; ViewerCommandTable.CliVersion and ShareManagerCommandTable.CliVersion (SiblingInstallRecordTests holds it).
#define ViewerCliVersion "1.21"
#define ShareManagerCliVersion "1.38"
[Registry]
#if FileExists(AddBackslash(SourceDir) + "viewer\FastMediaSorter_LITE.exe")
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Exe"; ValueData: "{app}\{#ViewerExe}"; Flags: uninsdeletekey; Components: viewer
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Channel"; ValueData: "installer"; Components: viewer
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "Version"; ValueData: "{#Version}"; Components: viewer
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter"; ValueType: string; ValueName: "ManifestVersion"; ValueData: "{#ViewerCliVersion}"; Components: viewer
#endif
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Exe"; ValueData: "{app}\{#CompanionExe}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Channel"; ValueData: "installer"
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "Version"; ValueData: "{#Version}"
Root: HKCU; Subkey: "Software\SZA\Programs\SerZhyAle.FastMediaSorter.ShareManager"; ValueType: string; ValueName: "ManifestVersion"; ValueData: "{#ShareManagerCliVersion}"

[UninstallDelete]
; The Share Manager writes companion.log next to its exe when that folder is writable;
; nothing else removes it (ticket 055 I-03, the same entries as the User installer).
Type: files; Name: "{app}\companion.log"
Type: files; Name: "{app}\companion.log.old"
Type: files; Name: "{app}\companion-*.log"
Type: files; Name: "{app}\companion\firewall-prepared.marker"
; Shared .NET 10 runtime and managed app\ payloads are wholly installer-owned (FMSWIN-1570).
Type: filesandordirs; Name: "{app}\dotnet"
Type: filesandordirs; Name: "{app}\app"
#ifndef NoExchange
; The exchange tree is wholly ours. Its DATA (certificate identity, settings, log) lives under
; %ProgramData%\FastMediaSorterExchange and is NEVER listed: it holds the identity paired
; producers pinned, and deleting it is a separate explicit choice (the service helper's remove
; verb keeps it, ticket 144 T-6).
Type: filesandordirs; Name: "{app}\exchange"
#endif
#ifdef HaveViewer
; The optional viewer's own run-time logs next to its exe (AppFileLogger) - not [Files]
; entries, so without these the install folder survives an uninstall that removed the viewer.
Type: files; Name: "{app}\current.log"
Type: files; Name: "{app}\previous.log"
Type: files; Name: "{app}\viewer-*.log"
#endif

[Icons]
; "--show": a bare launch obeys the manager's own "open the window at startup" option,
; which is OFF by default, so without the flag this Start-menu item would start a
; tray-only process and read as a click that did nothing. Clicking a shortcut IS the
; explicit "open it" gesture, the same one the viewer's Share Manager button makes.
Name: "{group}\{#AppShortcutName}"; Filename: "{app}\{#CompanionExe}"; Parameters: "--show"; IconFilename: "{app}\server-edition.ico"
Name: "{group}\{cm:UninstallProgram,{#AppShortcutName}}"; Filename: "{uninstallexe}"
; Same "--show" reasoning. A desktop icon matters more here than on the viewer: the
; console has no file association, nothing opens it by double-clicking a document, and
; the Start-menu entry sits under a product folder named after the VIEWER (the shared
; group), which is not where someone looks for a server they just installed. Create it
; on every install, including upgrades that remembered an unchecked desktop task.
Name: "{autodesktop}\{#AppShortcutName}"; Filename: "{app}\{#CompanionExe}"; Parameters: "--show"; IconFilename: "{app}\server-edition.ico"
#ifndef NoExchange
; Ticket 182 L-9: a Start-menu entry for the offline state collector (never the desktop). It runs
; with -Pause so the window stays readable, and it only reads: no service is touched.
Name: "{group}\{cm:CollectStateIcon}"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\collect-host-state.ps1"" -Pause"; WorkingDir: "{app}"; IconFilename: "{app}\exchange\fms-exchange-server.exe"
#endif
#ifdef HaveViewer
; The secondary role gets an entry ONLY when its component was ticked, and only in the Start
; menu - never the desktop: the server's own icon is the one that leads (ticket 132 section
; 3.3). Inno removes it with the rest of this installation's entries.
Name: "{group}\{#ViewerShortcutName}"; Filename: "{app}\{#ViewerExe}"; Components: viewer
#endif

[Run]
Filename: "https://serzhyale.github.io/FileDO/commander/"; Description: "{cm:OpenFileDoCommander}"; Flags: postinstall unchecked skipifsilent shellexec runasoriginaluser

[UninstallRun]
; FMSWIN-0931: the optional scheduled-operations service this copy registered goes with it (spec 222 7.7).
Filename: "{app}\FastMediaSorterCompanion.exe"; Parameters: "--remove-scheduled-service"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveScheduledService"

[Code]
const
  ShareServiceName = 'FastMediaSorterCompanionSFTP';
  { The User edition's frozen AppId, used only to DETECT it (spec §1.4 - the two
    editions never coexist as independent live installations). }
  UserEditionAppId = '{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}_is1';
  { This Server edition's own frozen AppId, used to tell an update apart from a first install. }
  ServerEditionAppId = '{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}_is1';

function IsLanguage(const Lang: String): Boolean;
begin
  Result := CompareText(ActiveLanguage, Lang) = 0;
end;

function UninstallKey: String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + UserEditionAppId;
end;

{ Is a User edition installed on this machine? Checked in both hives because that
  installer offers a per-user and an all-users mode. }
function UserEditionInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM, UninstallKey) or RegKeyExists(HKCU, UninstallKey);
end;

{ Is this an update of a Server edition that is already installed, rather than a first one? }
function PreviousServerInstallationExists: Boolean;
var
  ServerUninstallKey: String;
begin
  ServerUninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ServerEditionAppId;
  Result := RegKeyExists(HKLM, ServerUninstallKey) or
            RegKeyExists(HKLM, 'Software\WOW6432Node\' + ServerUninstallKey);
end;

function ServiceAlreadyRegistered: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\' + ShareServiceName);
end;

function MigrationNoticeText: String;
begin
  if IsLanguage('russian') then
    Result := 'На этом компьютере уже установлена пользовательская редакция {#UserEditionName}.' + #13#10#13#10 +
              'Серверная редакция не работает рядом с ней: обе редакции используют один и тот же канал управления, порт и ключ узла. Установка ПЕРЕНЕСЁТ текущее состояние (ключ узла, пароль, список папок, порт) в машинное хранилище и передаст раздачу службе Windows.' + #13#10#13#10 +
              'Отпечаток ключа узла сохранится - привязанные телефоны продолжат подключаться без повторной привязки. Медиа- и файловый менеджер останется установленным и продолжит работать.' + #13#10#13#10 +
              'Продолжить?'
  else if IsLanguage('ukrainian') then
    Result := 'На цьому комп''ютері вже встановлено користувацьку редакцію {#UserEditionName}.' + #13#10#13#10 +
              'Серверна редакція не працює поруч із нею: обидві редакції використовують один канал керування, порт і ключ вузла. Встановлення ПЕРЕНЕСЕ поточний стан (ключ вузла, пароль, список тек, порт) у машинне сховище й передасть роздачу службі Windows.' + #13#10#13#10 +
              'Відбиток ключа вузла збережеться - прив''язані телефони продовжать підключатися без повторної прив''язки. Медіа- та файловий менеджер залишиться встановленим і працюватиме далі.' + #13#10#13#10 +
              'Продовжити?'
  else
    Result := 'A User edition of {#UserEditionName} is already installed on this computer.' + #13#10#13#10 +
              'The Server edition cannot run alongside it: both editions use the same control channel, the same port and the same host key. Setup will MIGRATE the current state (host key, password, folder list, port) into the machine store and hand the sharing over to a Windows service.' + #13#10#13#10 +
              'The host-key fingerprint is preserved, so paired phones keep connecting without re-pairing. The media and file manager stays installed and keeps working.' + #13#10#13#10 +
              'Continue?';
end;

function SilentConflictText: String;
begin
  if IsLanguage('russian') then
    Result := 'Обнаружена пользовательская редакция {#UserEditionName}. Тихая установка серверной редакции поверх неё остановлена: она выполнила бы перенос состояния без вашего подтверждения. Запустите установщик в обычном режиме или передайте /MIGRATEFROMUSER, чтобы явно разрешить перенос.'
  else if IsLanguage('ukrainian') then
    Result := 'Виявлено користувацьку редакцію {#UserEditionName}. Тиху установку серверної редакції поверх неї зупинено: вона виконала б перенесення стану без вашого підтвердження. Запустіть установник у звичайному режимі або передайте /MIGRATEFROMUSER, щоб явно дозволити перенесення.'
  else
    Result := 'A User edition of {#UserEditionName} was detected. This silent Server installation was stopped because it would migrate your state without confirmation. Run Setup interactively, or pass /MIGRATEFROMUSER to allow the migration explicitly.';
end;

function ServiceFailedText: String;
begin
  if IsLanguage('russian') then
    Result := 'Не удалось зарегистрировать или запустить службу общего доступа. Файлы установлены; откройте Менеджер общего доступа и нажмите «Настройки менеджера..» -> «Хостинг» -> «Восстановить регистрацию службы». Подробности - в файле install-share-service.log в каталоге ProgramData\FastMediaSorterCompanion.'
  else if IsLanguage('ukrainian') then
    Result := 'Не вдалося зареєструвати або запустити службу спільного доступу. Файли встановлено; відкрийте Менеджер спільного доступу й натисніть «Налаштування менеджера..» -> «Хостинг» -> «Відновити реєстрацію служби». Подробиці - у файлі install-share-service.log у каталозі ProgramData\FastMediaSorterCompanion.'
  else
    Result := 'The folder-share service could not be registered or started. The files are installed; open the Share Manager and use "Manager settings.." -> "Hosting" -> "Repair the service registration". Details are in install-share-service.log under ProgramData\FastMediaSorterCompanion.';
end;

#ifdef NoExchange
{ --- preserving an existing Media Exchange Server selection (FMSWIN-1120) ---------------
  Release builds compile with /DNoExchange while the shipping gate is shut, so Inno Setup
  does not declare the `exchange` component or the `exchangeservice` task. Upgrading an
  installation that already carries them would silently overwrite Inno's ARP values and
  drop both tokens - hiding the local server UI in Share Manager and making the next
  exchange-enabled setup skip it. Capture the prior ARP selection in ssInstall before Inno
  overwrites it, inform an interactive user plainly that the exchange server is not
  updated, and merge the recorded tokens back into ARP in ssPostInstall (before ssDone
  relaunches the Share Manager). }
var
  PrevExchangeComponentSelected: Boolean;
  PrevExchangeServiceTaskSelected: Boolean;

function ServerUninstallKey: String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + ServerEditionAppId;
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

function PreviousServerHasExchangeSelection: Boolean;
var
  SelectedComponents, SelectedTasks: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Components', SelectedComponents) and
     CsvListHasToken(SelectedComponents, 'exchange') then
  begin
    Result := True;
    exit;
  end;
  if RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Tasks', SelectedTasks) and
     CsvListHasToken(SelectedTasks, 'exchangeservice') then
    Result := True;
end;

function ExchangeNotIncludedNoticeText: String;
begin
  if IsLanguage('russian') then
    Result := 'На этом компьютере уже установлен {#ExchangeServerName}, но эта сборка установщика его не включает.' + #13#10#13#10 +
              'Установленный {#ExchangeServerName} и его служба останутся без обновления, а их отметка в списке установленных компонентов будет сохранена для следующих обновлений.' + #13#10#13#10 +
              'Продолжить обновление остальных компонентов?'
  else if IsLanguage('ukrainian') then
    Result := 'На цьому комп''ютері вже встановлено {#ExchangeServerName}, але ця збірка інсталятора його не містить.' + #13#10#13#10 +
              'Встановлений {#ExchangeServerName} і його служба залишаться без оновлення, а їхня позначка у списку встановлених компонентів буде збережена для наступних оновлень.' + #13#10#13#10 +
              'Продовжити оновлення решти компонентів?'
  else
    Result := '{#ExchangeServerName} is already installed on this computer, but this setup package does not include it.' + #13#10#13#10 +
              'The installed {#ExchangeServerName} and its service will not be updated, and their recorded component selection will be kept for future upgrades.' + #13#10#13#10 +
              'Continue updating the other components?';
end;

procedure CapturePreviousExchangeSelection;
var
  PrevDir, TargetDir, SelectedComponents, SelectedTasks: String;
begin
  PrevExchangeComponentSelected := False;
  PrevExchangeServiceTaskSelected := False;
  if RegQueryStringValue(HKLM, ServerUninstallKey, 'InstallLocation', PrevDir) then
  begin
    PrevDir := RemoveBackslashUnlessRoot(Trim(PrevDir));
    TargetDir := RemoveBackslashUnlessRoot(Trim(ExpandConstant('{app}')));
    if (PrevDir <> '') and (CompareText(PrevDir, TargetDir) <> 0) and
       (not FileExists(ExpandConstant('{app}\exchange\fms-exchange-server.exe'))) then
      exit;
  end;
  if RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Components', SelectedComponents) then
    PrevExchangeComponentSelected := CsvListHasToken(SelectedComponents, 'exchange');
  if RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Tasks', SelectedTasks) then
    PrevExchangeServiceTaskSelected := CsvListHasToken(SelectedTasks, 'exchangeservice');
  if PrevExchangeComponentSelected or PrevExchangeServiceTaskSelected then
    Log('This setup does not include {#ExchangeServerName}; preserving prior ARP selection without updating exchange files.');
end;

procedure RestorePreviousExchangeSelection;
var
  CurrentValue, UpdatedValue: String;
begin
  if PrevExchangeComponentSelected then
  begin
    CurrentValue := '';
    RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Components', CurrentValue);
    UpdatedValue := CsvListEnsureToken(CurrentValue, 'exchange');
    if RegWriteStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Components', UpdatedValue) then
      Log('Preserved exchange in Inno Setup: Selected Components (' + UpdatedValue + ').')
    else
      Log('WARNING: failed to preserve exchange in Inno Setup: Selected Components.');
  end;
  if PrevExchangeServiceTaskSelected then
  begin
    CurrentValue := '';
    RegQueryStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Tasks', CurrentValue);
    UpdatedValue := CsvListEnsureToken(CurrentValue, 'exchangeservice');
    if RegWriteStringValue(HKLM, ServerUninstallKey, 'Inno Setup: Selected Tasks', UpdatedValue) then
      Log('Preserved exchangeservice in Inno Setup: Selected Tasks (' + UpdatedValue + ').')
    else
      Log('WARNING: failed to preserve exchangeservice in Inno Setup: Selected Tasks.');
  end;
end;
#endif

function MachineDataDir: String;
begin
  Result := ExpandConstant('{commonappdata}\FastMediaSorterCompanion');
end;

{ The per-user store of the User edition. In an elevated install this expands to the
  ELEVATING administrator's profile, which is usually NOT where the state lives - so
  it is passed only as a hint. The helper falls back to scanning the user profiles and
  refuses to guess when several hold an identity. }
function UserDataDirHint: String;
begin
  Result := ExpandConstant('{localappdata}\FastMediaSorterCompanion');
end;

function WorkerPath: String;
begin
  Result := ExpandConstant('{app}\companion\{#WorkerExe}');
end;

function MigrationAllowed: Boolean;
begin
  Result := (not UserEditionInstalled) or (not WizardSilent) or
            (CompareText(ExpandConstant('{param:MIGRATEFROMUSER|no}'), 'no') <> 0);
end;

#ifdef HaveViewer
{ The optional viewer is not offered next to an installed User edition: that edition already
  carries the viewer (its own directory, shortcut and file associations), and a second copy
  would race it for the single-instance mutex and the "default app" choice. The row stays on
  the page - nothing is hidden from the person who looks (ticket 132 section 3.3) - ticked
  off, disabled, and saying why. Index 2 = server, filedo, viewer in [Components] order, and the
  viewer's support items (codecs, pdf, ocr: ViewerSupportRows of them, L0307) are the rows right after
  it - the same User edition carries them too, so they are ticked off and disabled together. }
procedure InitializeWizard;
var
  Row: Integer;
begin
  if UserEditionInstalled then
  begin
    WizardForm.ComponentsList.ItemCaption[2] :=
      WizardForm.ComponentsList.ItemCaption[2] + ' ' + CustomMessage('ViewerBlockedSuffix');
    for Row := 2 to 2 + {#ViewerSupportRows} do
    begin
      WizardForm.ComponentsList.Checked[Row] := False;
      WizardForm.ComponentsList.ItemEnabled[Row] := False;
    end;
  end;
end;
#endif

function InitializeSetup: Boolean;
begin
  Result := True;
  if UserEditionInstalled then
  begin
    { Silent installs must fail clearly rather than migrate state unattended (spec §1.4),
      except when updating a Server edition that is already installed on this machine:
      install-share-service.ps1 runs Copy-State with -OnlyWhenTargetIsFresh so the live
      machine state is kept untouched. A first silent Server install next to a User
      edition still stops unless /MIGRATEFROMUSER is passed. }
    if WizardSilent then
    begin
      if (not PreviousServerInstallationExists) and (not MigrationAllowed) then
      begin
        SuppressibleMsgBox(SilentConflictText, mbError, MB_OK, IDOK);
        Result := False;
        exit;
      end;
    end
    else if SuppressibleMsgBox(MigrationNoticeText, mbConfirmation, MB_YESNO, IDYES) <> IDYES then
    begin
      Result := False;
      exit;
    end;
  end;
#ifdef NoExchange
  if PreviousServerHasExchangeSelection then
  begin
    Log('Existing Server installation includes {#ExchangeServerName}, which is not part of this setup and will not be updated.');
    if not WizardSilent then
      Result := SuppressibleMsgBox(ExchangeNotIncludedNoticeText, mbInformation, MB_OKCANCEL, IDOK) = IDOK;
  end;
#endif
end;

procedure RunHelperScript(const ScriptPath, Action: String; var ResultCode: Integer);
var
  Params: String;
begin
  ResultCode := -1;
  if not FileExists(ScriptPath) then
    exit;
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath + '"' +
            ' -Action ' + Action +
            ' -ExePath "' + WorkerPath + '"' +
            { The service must look for the bundled FileDO in THIS Program Files installation,
              not beside its staged copy under ProgramData (its default), which the worker's
              bundle check refuses for a service. Applies to install, repair, migrate-to-server
              and the in-place update alike - they all register through the one helper. }
            ' -FileDoRoot "' + RemoveBackslash(ExpandConstant('{app}')) + '"' +
            ' -DataDir "' + MachineDataDir + '"' +
            ' -UserDataDir "' + UserDataDirHint + '"';
  Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

#ifndef NoExchange
{ --- the Media Exchange Server (tickets 141 and 144) ------------------------------------
  Everything machine-affecting goes through the ONE helper, install-exchange-service.ps1, and
  only when the `exchangeservice` task was ticked or the service already exists: an upgrade where
  the task was not ticked never registers anything, and a machine that never had the service
  never gets one from an upgrade. The data directory is never touched by Setup. }
const
  ExchangeServiceName = 'FastMediaSorterExchangeServer';

function ExchangeServiceRegistered: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\' + ExchangeServiceName);
end;

function ExchangeHelperPath: String;
begin
  Result := ExpandConstant('{app}\exchange\install-exchange-service.ps1');
end;

function ExchangeExePath: String;
begin
  Result := ExpandConstant('{app}\exchange\fms-exchange-server.exe');
end;

function ExchangeMachineDataDir: String;
begin
  Result := ExpandConstant('{commonappdata}\FastMediaSorterExchange');
end;

{ The per-user store of a User-edition exchange server. In an elevated install this expands to
  the ELEVATING administrator's profile - a hint only, like UserDataDirHint above. }
function ExchangeUserDataDirHint: String;
begin
  Result := ExpandConstant('{localappdata}\FastMediaSorterExchange');
end;

{ The enrolled management user (Q144-1): the account that runs this Setup, whose SID the helper
  puts in the service's security descriptor so that user can start and stop without UAC. Read by
  PowerShell into a temp file (Inno has no SID API). Empty when it cannot be read or does not
  look like a SID - the helper then resolves it its own way, and never from a malformed value. }
function ExchangeManageSid: String;
var
  ResultCode: Integer;
  OutFile: String;
  Raw: AnsiString;
begin
  Result := '';
  OutFile := ExpandConstant('{tmp}\fms-exchange-manage-sid.txt');
  if not Exec('powershell.exe',
    '-NoProfile -ExecutionPolicy Bypass -Command "[System.IO.File]::WriteAllText(''' + OutFile +
    ''', [Security.Principal.WindowsIdentity]::GetCurrent().User.Value)"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    exit;
  if (ResultCode = 0) and LoadStringFromFile(OutFile, Raw) then
  begin
    Result := Trim(String(Raw));
    if Pos('S-1-', Result) <> 1 then
      Result := '';
  end;
end;

procedure RunExchangeHelper(const Verb: String; var ResultCode: Integer);
var
  Params: String;
  Sid: String;
begin
  ResultCode := -1;
  if not FileExists(ExchangeHelperPath) then
    exit;
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ExchangeHelperPath + '"' +
            ' -Action ' + Verb +
            ' -ExePath "' + ExchangeExePath + '"' +
            ' -DataDir "' + ExchangeMachineDataDir + '"' +
            ' -UserDataDir "' + ExchangeUserDataDirHint + '"';
  Sid := ExchangeManageSid;
  if Sid <> '' then
    Params := Params + ' -ManageSid "' + Sid + '"';
  Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function ExchangeServiceFailedText: String;
begin
  if IsLanguage('russian') then
    Result := 'Не удалось зарегистрировать или запустить службу {#ExchangeServerName}. Файлы установлены; откройте Менеджер общего доступа и повторите регистрацию службы в группе {#ExchangeServerName}. Подробности - в журнале в каталоге ProgramData\FastMediaSorterExchange.'
  else if IsLanguage('ukrainian') then
    Result := 'Не вдалося зареєструвати або запустити службу {#ExchangeServerName}. Файли встановлено; відкрийте Менеджер спільного доступу й повторіть реєстрацію служби в групі {#ExchangeServerName}. Подробиці - у журналі в каталозі ProgramData\FastMediaSorterExchange.'
  else
    Result := 'The {#ExchangeServerName} service could not be registered or started. The files are installed; open the Share Manager and register the service again from its {#ExchangeServerName} group. Details are in the log under ProgramData\FastMediaSorterExchange.';
end;

{ ssPostInstall: an existing service is REPAIRED (re-staged from the files just installed,
  certificate identity untouched); a new one is registered only when the task was ticked, taking
  the user's per-user store with it when one exists (migrate-to-service is the whole transaction -
  it validates the certificate fingerprint BEFORE registering, as migrate-to-server does for the
  share worker). Nothing else ever registers it. }
procedure ApplyExchangeService;
var
  ResultCode: Integer;
begin
  if ExchangeServiceRegistered then
  begin
    RunExchangeHelper('repair', ResultCode);
    if (ResultCode <> 0) and (ResultCode <> -1) then
      SuppressibleMsgBox(ExchangeServiceFailedText, mbError, MB_OK, IDOK);
    exit;
  end;
  if not WizardIsTaskSelected('exchangeservice') then
    exit;
  if DirExists(ExchangeUserDataDirHint) then
    RunExchangeHelper('migrate-to-service', ResultCode)
  else
    RunExchangeHelper('install', ResultCode);
  if ResultCode <> 0 then
    SuppressibleMsgBox(ExchangeServiceFailedText, mbError, MB_OK, IDOK);
end;

{ Uninstall: remove the service and its staged rule (the helper's remove verb) and then - this
  Setup being elevated - any program-scoped rule the Share Manager added for the installed exe.
  The data directory is KEPT: it holds the certificate identity paired producers pinned. }
procedure RemoveExchangeServiceAndRule;
var
  ResultCode: Integer;
begin
  if FileExists(ExchangeHelperPath) and ExchangeServiceRegistered then
    RunExchangeHelper('remove', ResultCode);
  if FileExists(ExchangeExePath) then
    Exec('netsh', 'advfirewall firewall delete rule name=all program="' + ExchangeExePath + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;
#endif

{ Stops the service, the Companion and the worker before Setup/Uninstall replaces or
  removes their files. Best-effort: a hiccup here must not abort Setup. -AppDir scopes
  the kill to THIS installation's processes, so another account's own sharing from
  another installation is left running (ticket 054 H-26). }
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

procedure StopEverythingWithRecord(const ScriptPath, RecordPath, LogPath: String);
var
  ResultCode: Integer;
  Params: String;
begin
  if not FileExists(ScriptPath) then
    exit;
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ScriptPath +
    '" -Action stop -AppDir "' + ExpandConstant('{app}') + '"';
  if RecordPath <> '' then
    Params := Params + ' -RecordPath "' + RecordPath + '"';
  if LogPath <> '' then
    Params := Params + ' -LogPath "' + LogPath + '"';
  Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure StopEverything(const ScriptPath: String);
begin
  StopEverythingWithRecord(ScriptPath, '', '');
end;

var
  { The Share Manager ran when Setup started (FMSWIN-0932, FMSWIN-1535): Setup ends it to
    replace its files, so Setup starts it again at the end in each recorded user session -
    in a silent or cross-session run too. }
  PrepareToInstallRan: Boolean;
  SetupCompletedSuccessfully: Boolean;
  StoppedItemsRestored: Boolean;
  ShareManagerMutexWasActive: Boolean;
  ShareManagerWasRunning: Boolean;
  ShareManagerRelaunched: Boolean;

procedure RestartShareServiceIfAutomatic;
var
  ResultCode: Integer;
begin
  Exec('powershell.exe',
    '-NoProfile -ExecutionPolicy Bypass -Command "Get-Service -Name ''' + ShareServiceName +
    ''' -ErrorAction SilentlyContinue | Where-Object { $_.StartType -eq ''Automatic'' -and $_.Status -ne ''Running'' } | Start-Service -ErrorAction SilentlyContinue"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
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
  Exe := ExpandConstant('{app}\{#CompanionExe}');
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
    Log('Share Manager could NOT be started again after Setup (code ' + IntToStr(ResultCode) + ').');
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
  ShareManagerMutexWasActive := CheckForMutexes('FastMediaSorterCompanionSingleInstanceMutex');
  ShareManagerRelaunched := False;
  RecordPath := CompanionSessionsRecordPath;
  StopLogPath := CompanionStopLogPath;
  ExtractTemporaryFile('stop-companion.ps1');
  StopEverythingWithRecord(ExpandConstant('{tmp}\stop-companion.ps1'), RecordPath, StopLogPath);
  LogLinesFromFile(StopLogPath);
  ShareManagerWasRunning := FileExists(RecordPath) or ShareManagerMutexWasActive;
  if ShareManagerWasRunning then
    Log('Share Manager was running before Setup: Setup ended it and will start it again when done.')
  else
    Log('Share Manager was not running before Setup.');
  if not CloseIdleViewerIfSilent then
  begin
    Log('The viewer is still open: silent Setup stops here, before any file is changed.');
    Result := CustomMessage('ViewerStillOpen');
    exit;
  end;
  if WizardSilent then
    LogLockedFileHolders;
end;

function LaunchShareManager: Boolean;
var
  ResultCode: Integer;
  Exe: String;
  Launched: Boolean;
begin
  Result := False;
  Exe := ExpandConstant('{app}\{#CompanionExe}');
  if not FileExists(Exe) then
    exit;
  { --show: a bare launch obeys the Manager's own "open the window at startup" option
    (off by default). Here the user explicitly asked to configure the roots now.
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

procedure PrepareInstalledWorkerFirewallRule;
var
  ResultCode: Integer;
  TcpOk: Boolean;
  UdpOk: Boolean;
  Exe: String;
begin
  { REMOTE-CONTROL 0.29 rule 34 (Q3) + canon invariant 11: prepare the program-scoped TCP+UDP
    rules for the installed worker copy (distinct from the service's staged copy under
    ProgramData\FastMediaSorterCompanion\bin\) so personal-mode linking needs zero UAC
    prompts. NEVER delete by rule name alone (FMSWIN-0372), and NEVER open a listening
    port or write server-features.enabled here. }
  Exe := WorkerPath;
  if not FileExists(Exe) then
    exit;
  Exec('netsh', 'advfirewall firewall delete rule name=all program="' + Exe + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  TcpOk := Exec('netsh', 'advfirewall firewall add rule name="FastMediaSorter Companion SFTP" dir=in action=allow program="' + Exe + '" protocol=TCP profile=domain,private,public enable=yes',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
  UdpOk := Exec('netsh', 'advfirewall firewall add rule name="FastMediaSorter Companion SFTP" dir=in action=allow program="' + Exe + '" protocol=UDP profile=domain,private,public enable=yes',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
  if TcpOk and UdpOk then
  begin
    SaveStringToFile(ExpandConstant('{app}\companion\firewall-prepared.marker'),
      'prepared ' + GetDateTimeString('yyyy/mm/dd hh:nn:ss', '-', ':') + #13#10, False);
    Log('Prepared program-scoped TCP and UDP firewall rules for installed fms-share-worker.exe.');
  end
  else
    Log('WARNING: could not prepare program-scoped TCP/UDP firewall rules for installed fms-share-worker.exe (code ' + IntToStr(ResultCode) + ').');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
#ifdef NoExchange
  if CurStep = ssInstall then
    CapturePreviousExchangeSelection;
#endif
  if CurStep = ssPostInstall then
  begin
    { ONE call does the whole transaction in the documented order: stop the User
      worker, copy and validate the state (aborting before registration on any
      fingerprint mismatch), lock down the machine directory, register the service,
      add the firewall rule, start and verify. With nothing to migrate it degrades to
      a plain fresh install - so there is one code path, not two. }
    RunHelperScript(ExpandConstant('{app}\install-share-service.ps1'), 'migrate-to-server', ResultCode);
    if ResultCode <> 0 then
      SuppressibleMsgBox(ServiceFailedText, mbError, MB_OK, IDOK);
    PrepareInstalledWorkerFirewallRule;
#ifndef NoExchange
    ApplyExchangeService;
#endif
#ifdef NoExchange
    RestorePreviousExchangeSelection;
#endif
  end;

  { The service is up but shares nothing until roots are chosen - it must never guess
    which folders to publish (spec §0.1). So the last step is to open the console. }
  if (CurStep = ssDone) and (not WizardSilent) and WizardIsTaskSelected('openmanager') then
    ShareManagerRelaunched := LaunchShareManager;
  { Whatever ran before Setup runs again, interactive or silent (FMSWIN-0932). }
  if CurStep = ssDone then
  begin
    SetupCompletedSuccessfully := True;
    RelaunchShareManagerToTray;
    StoppedItemsRestored := True;
  end;
end;

{ If Setup was aborted or rolled back after PrepareToInstall stopped the service or
  Share Manager, log any file holders and restart everything that was stopped (FMSWIN-1594). }
procedure DeinitializeSetup;
begin
  if PrepareToInstallRan and (not SetupCompletedSuccessfully) and (not StoppedItemsRestored) then
  begin
    StoppedItemsRestored := True;
    Log('Setup ended before completion (aborted or rolled back); recording file holders and restarting everything Setup stopped.');
    LogLockedFileHolders;
    RestartShareServiceIfAutomatic;
    RelaunchShareManagerToTray;
  end;
end;

{ The Share Manager's logon autostart (HKCU Run value "FastMediaSorterShare", written by
  AutostartManager at run time) is not removed by any [Registry] entry, so uninstall left
  a dead Startup-apps entry Windows tried at every logon (ticket 055 I-03). Removed only
  when it points into THIS installation: the User edition's Share Manager, installed
  elsewhere, writes the same value name. Mirrors RemoveShareManagerAutostart in
  FastMediaSorter.iss. }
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
var
  ResultCode: Integer;
begin
  if CurUninstallStep <> usUninstall then
    exit;

  { Stop and DELETE the service, drop the folder ACEs we recorded and the firewall
    rule - before any file is removed, so nothing is left holding a listening port or
    an orphaned SCM registration. The state directory is deliberately kept: it holds
    the identity paired phones pinned, and deleting it is a separate explicit choice
    documented on the Server page. }
  RunHelperScript(ExpandConstant('{app}\install-share-service.ps1'), 'remove', ResultCode);
  if FileExists(WorkerPath) then
    Exec('netsh', 'advfirewall firewall delete rule name=all program="' + WorkerPath + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
#ifndef NoExchange
  RemoveExchangeServiceAndRule;
#endif
  StopEverything(ExpandConstant('{app}\stop-companion.ps1'));
  RemoveExplorerContextMenu;
  RemoveShareManagerAutostart;
end;
