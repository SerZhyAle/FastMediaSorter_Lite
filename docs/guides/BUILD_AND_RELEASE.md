# Сборка и Релиз - два разных понятия

Этот файл - единый источник правды о том, что такое "сборка" и что такое "релиз" в проекте,
и какими скриптами они выполняются. Цель: тестовая **сборка** не должна стоить ни минуты
GitHub Actions, а **релиз** не должен ничего забыть.

## Золотое правило биллинга

> GitHub Actions ([.github/workflows/release.yml](../../.github/workflows/release.yml)) запускается
> **только при push тега `v*`**. Больше ничто (push в `main`, в любую ветку, правки доков) его не триггерит.

Следствие: пока не запушен тег `vYY.M.D.HHmm`, на GitHub **не тратится ни одной платной минуты**.
Поэтому "сборка" (которая тега не создаёт) по определению бесплатна, а единственная команда,
запускающая платную работу - это `git push origin <tag>` внутри релизного флоу.

---

## Что вообще собирается: три exe в одной папке

| exe | Проект | Рантайм | Чем делается | Для кого |
| --- | --- | --- | --- | --- |
| `FastMediaSorter_LITE.exe` | `src/Modern/FastMediaSorter.Modern.vbproj` | net10.0-windows, x64, self-contained single-file | **только `dotnet publish`** | мейнлайн: Win10 1607+ / 11 / Server 2016+ |
| `FastMediaSorter_x86.exe` | `src/FastMediaSorter.vbproj` | net48, x86 | `msbuild` | Win7/8.1 и 32-битная Windows |
| `FastMediaSorterCompanion.exe` | `src/FastMediaSorterCompanion/` | net10, x64 | `dotnet publish` | Share Manager, без изменений |

Имя `FastMediaSorter_LITE.exe` заморожено и теперь принадлежит **мейнлайну** (x64) - он встаёт
на место установленного exe. Оба вьюера кладутся **рядом, в одну папку** и делят соседние
библиотеки (кодеки/OCR/воркер). Это **одна программа**: общий мьютекс, общая ветка реестра,
общие настройки - второй запуск просто передаёт файл в уже открытое окно, а не поднимает второе.
Нативные рантаймы каждый берёт из одного и того же дерева по битности своего процесса
(`libvlc\win-x64` vs `win-x86`, `x64\` vs `x86\` у tesseract).

> ### Главное правило сборки
> **`msbuild` сам по себе НЕ делает мейнлайн-exe.** Из решения он собирает net48-вьюер
> (`bin\Release\FastMediaSorter_x86.exe`); net10-проекты (`Modern`, Companion) в решении тоже
> компилируются, но их msbuild-выхлоп - обычный framework-dependent exe в собственной папке проекта
> (`src\Modern\bin\Release\net10.0-windows\`), а не то, что мы отгружаем: self-contained single-file
> включается только при `-r win-x64`. Готовый `FastMediaSorter_LITE.exe` появляется **только** после
>
> ```powershell
> dotnet publish src\Modern\FastMediaSorter.Modern.vbproj -c Release -r win-x64
> ```
>
> **Любой скрипт или шаг, который зовёт msbuild, а потом ищет `FastMediaSorter_LITE.exe` - сломан.**
> Поэтому каждый упаковщик ([build.ps1](../../build.ps1),
> [scripts/Build-Installer.ps1](../../scripts/Build-Installer.ps1),
> [scripts/Build-OfflineRelease.ps1](../../scripts/Build-OfflineRelease.ps1),
> [release.yml](../../.github/workflows/release.yml), [publishing/msix/build-msix.ps1](../../publishing/msix/build-msix.ps1))
> делает **свой** `dotnet publish` модерн-проекта и кладёт в пакет **оба** exe.

**Нужно локально и на CI-раннере:** .NET 10 SDK (он уже стоял ради Companion) + MSBuild (VS 2022).

**Нужно локально для сервера обмена** (`exchange-server\`, Go-модуль этого репозитория, спецификация 133):
**64-битный** Go той версии, что записана в `exchange-server\go.mod` (`go 1.26`, `toolchain go1.26.8`).
Первым в `PATH` может стоять 32-битный `go` - скрипты сборки и тестов сами ищут 64-битный
(`%ProgramFiles%\Go\bin\go.exe`, затем `PATH`) и проверяют `GOHOSTARCH`. Без Go всё остальное
собирается как раньше, а сервер обмена честно помечается `SKIPPED` - никогда не "собран".

**Сервер обмена в локальной сборке (тикет 141).** Корневой `build.ps1` собирает и кладёт сервер обмена в
оба установщика **по умолчанию**: голый `.\build.ps1` собирает всё. `-SkipExchange` оставляет его вне
сборки целиком (ни Go-сборки, ни папки `exchange\`, ни компонента). Без 64-битного Go сборка **падает**,
а не пропускает его молча.

**Шлюз поставки сервера обмена (тикет 141; правило владельца, 133 §8: до рунга 2, пока не заморожен
протокол, ничто из этого модуля не попадает в РЕЛИЗНЫЙ пакет).** Это отдельный шлюз, и `build.ps1` его не
трогает. Упаковщики включают дерево **по умолчанию выключенным** одним явным ключом:
- `-IncludeExchange` у `scripts\Build-Installer.ps1`, `scripts\Build-ServerInstaller.ps1` и
  `scripts\Build-OfflineRelease.ps1` (корневой `build.ps1` передаёт его в обе сборки установщиков сам,
  пока не указан `-SkipExchange`; без Go сборка **падает**, а не пропускает);
- `INCLUDE_EXCHANGE: 'false'` в самом верху [release.yml](../../.github/workflows/release.yml) - переворот
  в одну строку; он же включает шаги `actions/setup-go` (закреплён на SHA коммита v6.5.0,
  `go-version-file: exchange-server/go.mod`, кэш модулей), `go test ./...` и
  `exchange-server\build.ps1` перед стейджингом.

Шлюз закрыт: в стейдже **нет** папки `exchange\` (стейдж, где она есть, останавливает сборку), а ISCC
зовётся с `/DNoExchange` - компонент `exchange`, задача `exchangeservice`, их `[Files]`, тексты и код
удаления вырезаются из обоих `.iss` (`#ifndef NoExchange`). Шлюз открыт: сборка **падает**, если нет
`fms-exchange-server.exe` или `.sha256` (пакет, обещающий компонент без бинарника, хуже упавшей сборки),
а дерево `exchange\` из пяти файлов (exe, `.sha256`, `enable-exchange-server.ps1`,
`install-exchange-service.ps1`, `README.txt`) кладёт один скрипт -
[scripts/Stage-ExchangePayload.ps1](../../scripts/Stage-ExchangePayload.ps1). Два исключения действуют **всегда**,
независимо от шлюза: `exchange\*` в `Excludes` подстановочного (wildcard) копирования `core` в `FastMediaSorter.iss`
(иначе "неотмеченный" компонент ставился бы самим `core`) и пропуск `exchange\*` в общих циклах копирования
`bin\Release` (дерево попадает в стейдж только через скрипт). MSIX дерево не получает **никогда**
(`build-msix.ps1` исключает его и проверяет стейдж после копирования). Пре-флайт `Build-OfflineRelease.ps1`
падает до сборки, если в `release.yml` шлюз открыт, а `-IncludeExchange` не передан: иначе он проверял бы не
тот пакет, который соберёт релиз.

**Инсталлятор** ([publishing/installer/FastMediaSorter.iss](../../publishing/installer/FastMediaSorter.iss)) ставит **оба** exe,
а ярлык, запуск после установки и файловые ассоциации наводит на тот, который **реально пойдёт**
на этой машине (`UseModernExe`: Windows 10 build >= 14393 -> мейнлайн, иначе x86-собрат).
`MinVersion` инсталлятора по-прежнему `6.1` (Win7).

**Второй инсталлятор - серверная редакция.**
[publishing/installer/FastMediaSorterServer.iss](../../publishing/installer/FastMediaSorterServer.iss) пакует
**отдельный продукт**: раздачу папок как службу Windows (`FastMediaSorterCompanionSFTP`), которая
стартует с загрузкой и раздаёт без входа в систему. Ведёт сервер (Share Manager, Go-воркер, FileDO и
два повышающих helper-скрипта), а медиа- и файловый менеджер лежит в нём **неотмеченным** компонентом
`viewer` с теми же оффлайн-пунктами под ним, что у пользовательского установщика: `viewer\codecs`
(видео-кодеки VLC), `viewer\pdf` (PDFium) и `viewer\ocr` (модели OCR). Набор возможностей у двух
установщиков общий, различаются только выбор по умолчанию, права и служба (L0307). У него **свои**
`AppId`, ARP-имя, папка установки, имя ассета и пакет winget - иначе `winget upgrade` перепутал бы две
редакции. Собирается [scripts/Build-ServerInstaller.ps1](../../scripts/Build-ServerInstaller.ps1) (и внутри
`build.ps1`), а на релизе - тем же `.iss` из [release.yml](../../.github/workflows/release.yml).
Полностью: [SERVER_EDITION_BUILD_AND_TEST.md](SERVER_EDITION_BUILD_AND_TEST.md).

**Пара установщиков из одного стейджа (L0307).** Пользовательский стейдж одной версии кормит оба
установщика: после сборки пользовательского `Build-Installer.ps1` / `Build-OfflineRelease.ps1` /
`release.yml` пишут рядом со стейджем манифест `<стейдж>.payload.json` (версия, режим моделей OCR
`none` / `fast` / `best`, состояние шлюза обмена, размер и SHA-256 каждого файла) и отказываются его писать,
если стейдж не полон для выбранных опций (нет libvlc, PDFium, моделей, Share Manager, FileDO или версии
exe не совпадают). Серверный стейдж выводится из него: `scripts\Stage-ServerViewerPayload.ps1` кладёт
файлы вьюера в `viewer\`, а оффлайн-поддержку (libvlc, PDFium, модели) - в `viewer-support\`; отсутствие
манифеста, чужая версия, изменённый, удалённый или добавленный после записи файл останавливают сборку с
понятным сообщением. Параметры обоих `.iss` берутся из манифеста: `/DNoExchange` (шлюз закрыт),
`/DNoOcrModels` (`-SkipOcr`: пара собрана без моделей - явный выбор обоих установщиков, мастер тогда
говорит, что модели скачаются при первом использовании OCR) и `/DOcrBest`. В `[Files]` нет
`skipifsourcedoesntexist` у оффлайн-поддержки: отсутствующая нагрузка роняет компиляцию, а не даёт
меньший, на вид полный установщик. Карта компонентов и путей - `scripts\installer-components.json`; её
держит `tests\Integration\InstallerComponentParity.ps1` (без реальной установки: установка, обновление и
соседство - ручной прогон на отдельной машине).

**Оффлайн-payload** ([scripts/Prepare-OcrOfflinePayload.ps1](../../scripts/Prepare-OcrOfflinePayload.ps1))
по умолчанию **вырезает** 32-битные нативы (~100 МБ): x86-вьюер догрузит их сам при первом запуске.
Нужен полностью оффлайновый x86 - зовите с `-KeepX86`.

> x86-вьюер пока **не урезан** по фичам: в нём те же OCR/перевод/Share, что и в мейнлайне.
> Отдельный "тонкий" x86 без этих подсистем - будущий шаг, не текущее состояние.

---

## 1. СБОРКА (build) - локально, бесплатно

**Что это:** собрать exe, проверить вручную, при удаче - закоммитить. Всё на своей машине.

**Чем делается:** [build.ps1](../../build.ps1) - собирает **все три** программы в одну команду.

```powershell
.\build.ps1
```

Что происходит:
1. Находит MSBuild (vswhere), restore NuGet, `Rebuild` в Release -> `bin\Release\FastMediaSorter_x86.exe`.
2. `dotnet publish` модерн-проекта -> `bin\ModernPublish\`, затем кладёт мейнлайн-exe рядом
   с x86-собратом в `bin\Release\`.
3. `dotnet publish` Companion -> `bin\CompanionPublish\FastMediaSorterCompanion.exe`.
   Затем [scripts/Test-ArtifactVersion.ps1](../../scripts/Test-ArtifactVersion.ps1) читает ресурс версии
   каждого exe, собранного **в этом прогоне**, и сверяет с единым штампом сборки; если хоть один
   несёт другую версию (или `1.0.0.0` - publish без версии), сборка останавливается **до** раскладки.
   Между ними (после Companion) [exchange-server/build.ps1](../../exchange-server/build.ps1) собирает
   сервер обмена -> `bin\ExchangePublish\fms-exchange-server.exe` (windows/amd64, без cgo, тот же штамп
   версии в ресурсе PE, рядом `.sha256`; проверяется PE machine `0x8664`). Нет 64-битного Go - строка
   `exchange server: SKIPPED` и сборка идёт дальше.
4. Копирует **оба** вьюера + Companion + воркер (`companion\`) и - если он собран в этом прогоне -
   сервер обмена (`exchange\`: exe, `.sha256`, содержимое `exchange-server\package\` и два helper-скрипта
   из `publishing\installer\`, если они уже есть) в рабочие папки (`C:\GD\i\`, `C:\GD\tc\SZA\_APP\`).
   Установщики дерево `exchange\` берут **только с ключом `-IncludeExchange`**: `build.ps1` передаёт его
   по умолчанию (`-SkipExchange` снимает), а упаковщики сами по себе - нет. Из `core` оно исключено всегда,
   а неотмеченный компонент `exchange` приходит лишь вместе с ключом.
5. Пакует оффлайновый инсталлятор: зовёт [scripts/Build-Installer.ps1](../../scripts/Build-Installer.ps1)
   с `-SkipBuild` (пересборки нет - берётся уже собранный `bin\Release`) и с версией,
   которую только что проставил билд, -> `dist\FastMediaSorter-<версия>-windows-x64-setup.exe` + `.sha256`.
   Нужен Inno Setup 6; если его нет - шаг падает с подсказкой `winget install JRSoftware.InnoSetup`.
6. Пакует инсталлятор **серверной редакции** ([scripts/Build-ServerInstaller.ps1](../../scripts/Build-ServerInstaller.ps1),
   тоже `-SkipBuild`) -> `dist\FastMediaSorter-<версия>-windows-x64-server-setup.exe` + `.sha256`.
   Собирается из той же версии и того же воркера, что и обычный пакет: серверный пакет из
   позапрошлой сборки - это ровно тот способ, которым на машину уезжает устаревший воркер.
7. **Тег НЕ создаётся, на GitHub ничего не уходит.**

Флаги: `-SkipModern` (без x64-мейнлайна), `-SkipCompanion` (без Share Manager),
`-SkipExchange` (без сервера обмена целиком - Go-модуля `exchange-server\`, его папки и компонента в
установщиках; по умолчанию сервер обмена собирается и входит в оба установщика как неотмеченный компонент;
шлюз поставки этим ключом не управляется, см. выше),
`-SkipInstaller` (без упаковки setup.exe - самая долгая часть),
`-SkipServerInstaller` (без серверного пакета),
`-InstallerIncludeBest` / `-InstallerSkipOcr` (что класть в пакет из OCR-моделей:
по умолчанию - лёгкие `fast`), `-NoClean` (без предварительной уборки).

Что где лежит после сборки:
- `bin\Release\` - **это и есть форма дистрибутива**: оба exe + общие библиотеки рядом.
- `bin\SingleFile\` - "тонкий" standalone x86-вьюер (exe сам по себе, нативы тянет
  в `%LOCALAPPDATA%` при первом запуске).
- `bin\ModernPublish\`, `bin\CompanionPublish\` - сырые выхлопы `dotnet publish`;
  `bin\ExchangePublish\` - выхлоп сборки сервера обмена.
- `dist\` - готовый `setup.exe` под эту сборку (свой `dist\`-прунинг делает сам
  упаковщик, оставляя текущую версию).

**Флоу:**
1. `.\build.ps1`
2. Прогнать **оба** вьюера из `bin\Release\` (чек-лист ниже).
3. Если хорошо - `git add -A && git commit`. Если надо - `git push` (это всё ещё **бесплатно**:
   push в ветку Actions не запускает).

### Что проверить руками после сборки (оба exe)

Оба вьюера - одна программа, но **разные рантаймы**, и регрессия спокойно живёт только в одном из них:

- [ ] `bin\Release\FastMediaSorter_LITE.exe` (x64, net10) - открывается папка, листание, картинки.
- [ ] `bin\Release\FastMediaSorter_x86.exe` (net48) - то же самое.
- [ ] Видео в **обоих**: нативы разной битности берутся из одного дерева - самое хрупкое место
      двух-exe раскладки. Учтите, что видео-тракты у них разные: x86 играет H.264 через
      IE WebBrowser с фолбэком на LibVLC, мейнлайн - только LibVLC (иначе внешний плеер).
- [ ] Единство приложения: запустить один exe, потом **второй** с файлом в аргументе - файл должен
      уехать в **уже открытое** окно (общий мьютекс), а не поднять второе.
- [ ] Настройки, выставленные в одном exe, видны во втором (общая ветка реестра).
- [ ] Трогали OCR/перевод или Share - проверьте в **мейнлайне** (в Store/MSIX едет только он),
      но помните, что в x86 этот код тоже есть.

**Запрещено в рамках сборки:** `git tag v*` и `git push --tags` / `git push origin v*`.
Это уже релиз (см. ниже) и это платно.

> Когда меня (Claude) просят "сделай сборку" / "собери" / "проверь сборку" - я выполняю
> **только** этот локальный флоу и **никогда** не создаю и не пушу тег без явной команды "релиз".

---

## 2. РЕЛИЗ (release) - GitHub + публикации, платно

**Что это:** обновить документацию и сайт, собрать на GitHub, опубликовать в winget и Microsoft Store.

**Оркестратор:** [scripts/Release.ps1](../../scripts/Release.ps1) - прогоняет пре-флайт (тесты, проверки
сайта и глифов, локальная контрольная сборка, версия внутри собранного - чтобы НЕ платить за заведомо
падающий CI), создаёт и пушит тег, печатает чек-лист публикаций.

```powershell
# 1) Сухой прогон - весь пре-флайт (тесты, сайт, глифы, сборка всех трёх ассетов, их версия). БЕЗ push (бесплатно):
.\scripts\Release.ps1

# 2) Реальный релиз - то же самое, но в конце пушит тег и запускает GitHub Actions:
.\scripts\Release.ps1 -Push
```

The preflight has eleven numbered local steps in the order implemented by `scripts/Release.ps1`; step 5, the Store
channel, adds a verdict row only when the channel answers. The cheap steps 1-5 run before the tests, and a defect
they find stops the run before step 6: its fix changes the files, so the tests would run twice. Each child reports through
`CHECK-VERDICT` (0 - прошло, 1 - дефект, 2 - не удалось проверить), а кто какую проверку запускает,
записано в [scripts/check-placement.jsonl](../../scripts/check-placement.jsonl):

1. **Страницы сайта** (`scripts/Build-SitePages.ps1 -Check`): сгенерированные языковые страницы, страницы
   доверия, `robots.txt` и `sitemap.xml` совпадают со своими источниками.
2. **Glyphs** (`scripts/Sync-IconGlyphs.ps1 -Check`): vendored glyphs match the catalog.
3. **Exchange mark** (`scripts/Sync-ExchangeMark.ps1 -Check`): artwork and provenance match the catalog.
4. **Ворота обменного сервера и живой трансляции** (`scripts/Test-FeatureGates.ps1`): каждое открытое
   `INCLUDE_EXCHANGE`, `ExchangeFeatures.Offered` и `LiveBroadcastFeatures.Offered` обязано называть
   в зафиксированном файле доказательств (`docs/specifications/exchange-gate-evidence.md`,
   `docs/specifications/live-broadcast-gate-evidence.md`) ранг и дату открытия (177 раздел 3 пункт 3);
   выключатель без ворота в таблице - дефект. Релиз никогда не открывает ворота сам.
5. **Microsoft Store channel, read-only** (`scripts/lib/StoreChannel.ps1`, the canon's shared Store preflight,
   `WINDOWS-STORE` 0.4 section D rules 21 and 23; L0305): stops the release when a Store submission is already
   pending, when the package version is not above the live one or when the price is not Free. With the channel
   unconfigured, expired or refused it prints one line that the Store step is manual and adds no row to the
   verdict, so an absent channel never fails a release. The Store upload itself stays a manual step.
6. **Тесты** ([scripts/Run-AllTests.ps1](../../scripts/Run-AllTests.ps1)): вьюер (net48 + net10),
   Share Manager, Go-воркер в его собственном репозитории и сверка реестра размещения. Красный
   результат останавливает релиз - `release.yml` тестов **не гоняет**, так что другой возможности
   их увидеть до публикации нет. Отключается `-SkipTests`. Пересобранные там артефакты проверяются
   перед публикацией только по версии: она читается из ресурсов всех программ и обоих `setup.exe`, а
   вьюер .NET 10 и оба Share Manager запускаются и сами отвечают на `version --json`
   (`scripts/Test-ArtifactVersion.ps1 -Run`, `BUILD-EVIDENCE` rule 8).
7. **Published site quality** (`scripts/Test-SiteQuality.ps1`): generated and authored pages satisfy the
   documentation quality gates. This is a separate step from checking source/render agreement.
8. **Контрольная сборка** ([scripts/Build-OfflineRelease.ps1](../../scripts/Build-OfflineRelease.ps1)):
   собирает ровно то же, что и CI, - ZIP, обычный `setup.exe` и **серверный** `server-setup.exe`.
   Ассет, который собирает workflow, но не собирает пре-флайт, впервые проверяется уже на
   платном красном job'е. Отключается `-SkipLocalCheck`. Без Inno Setup пре-флайт **падает** до
   сборки (раньше он собирал один ZIP, пропускал оба установщика и всё равно был зелёным).
   Запускается, только если шаги 1-7 прошли: заведомо заблокированному релизу не нужна ещё и долгая
   сборка, чтобы это сообщить.
9. **Версия внутри артефактов** (`scripts/Test-ArtifactVersion.ps1`): три exe из stage, Share Manager
   серверной редакции и оба `setup.exe` несут именно ту версию, которую ставит тег. Читается ресурс
   версии самого файла, а не исходники - устаревший exe согласен с любой проверкой по исходникам.
10. **Image backend in the artifacts** (`scripts/Test-ImageBackendArtifacts.ps1`, specification 270): no
   ImageSharp in any staged program, single-file bundle or the x86 exe's embedded payload, no rollback
   `*.previous-*.exe` copy in a stage, `Magick.Native` as one separate file beside the mainline and the
   Share Manager and in neither bundle (it has LGPL parts, ticket FMSWIN-1268),
   `x86\libwebpdecoder.dll` beside the x86 exe, and notices that name what ships, with the
   LGPL texts and the source offer. Read from the
   built bytes, for the User stage, the Server stage and the Server setup's optional viewer.
11. **WebView2 host in the artifacts** (`scripts/Test-HtmlHostArtifacts.ps1`, specification 275): one x64
   WebView2 loader from the pinned SDK in `webview2\win-x64` beside each staged viewer, none in the
   Manager-only Server root. Read from the same three stages as step 10.
12. **No conformance verb in the artifacts** (`scripts/Test-RemoteConformanceAbsent.ps1`, REMOTE-CONTROL 0.6
   rule 17 and case R13, ticket FMSWIN-0373): neither test verb of the conformance build is in any file of
   the same three stages, as ASCII or UTF-16 (the exe, its single-file bundle and the text files alike).
   The compile constant that builds those verbs is defined in no project, script or workflow.

Итог - одна строка `Release-Preflight: PASS (v26.9.25.1700; 12 of 12 steps passed)` (`11 of 11`, пока шаг 5
не дал строки: канал Store не настроен). Тег создаётся
**только при чистом PASS**. Шаг, пропущенный через `-SkipTests` или `-SkipLocalCheck`, делает вердикт
`COULD NOT VERIFY` (пропущенный шаг никто не проверил), поэтому эти ключи годятся для быстрого сухого
прогона, но с `-Push` тег не создадут.

A bare PASS (12 verdict rows, 11 while the Store channel is manual) proves the automated preflight for the named version. Candidate scope, security
disposition and real prior-install upgrade acceptance remain required under specifications 264-268.
A dry run can inspect a dirty working tree with `-AllowDirty`, but `-Push` requires a clean tree and
refuses a changed commit, branch or tree after preflight. The net48 build regenerates the tracked
`src/My Project/VersionInfo.vb`, so commit its generated candidate-version stamp before `-Push`.
The preflight also refuses a version whose stage or release artifact exists and was not built by it; choose a fresh
version to preserve that output.
The preflight keeps a receipt in `dist/release-receipt.json`: each step's verdict, duration and inputs key.
Run the same `-Version` again and a step that passed on unchanged files is not run again, so only what failed
is repeated, and `-Push` after a passed dry run uses its candidate without building another. A changed file
runs the steps again; `-Fresh` ignores the receipt. Only a full PASS creates the tag, as before.
A full test PASS alone accepts neither an installer nor a device row. During readiness work without a
GitHub operation, run the child checks directly: `Release.ps1` itself inspects Git state. Preserve the
exchange packaging gate (`INCLUDE_EXCHANGE: 'false'`, no `-IncludeExchange`). Move `[Unreleased]` entries
and regenerate released What's new only in the separately authorized release flow, using its one
mechanically derived version. After that release exists, inspect its ZIP, two setups and three SHA-256
sidecars, reconcile the availability matrix, and run `Store-Prepublish-Checks.ps1 -Expect <version>`
against the published hashes before either winget PR. Store remains a separate optional User-only channel.

**Google Drive sign-in client (specification 269, Q269-7).** The Share Manager signs in to Google Drive with
the desktop OAuth client of the owner's Google Cloud project. A build receives it only as two MSBuild
properties, `FmsDriveClientId` and `FmsDriveClientSecret`, which MSBuild takes from same-named environment
variables and turns into assembly metadata read by `ExchangeDriveClientConfig.Resolve`. `release.yml` sets them
on the Share Manager publish step from the repository secrets `FMS_DRIVE_CLIENT_ID` and `FMS_DRIVE_CLIENT_SECRET`;
a local packager (the MSIX build included) gets them only when the owner sets both variables in that shell. With
either value missing the exe carries no metadata and the Drive page says the sign-in is not configured in this
build. No file of the repository holds a value (`DriveClientDeliveryTests`); access and refresh tokens never
leave the user's DPAPI file. The Google Cloud side (project, Drive API, consent screen with the one
`drive.appdata` scope, the Desktop-app client) and the acceptance rows are specification L0306. A secret reference in the workflow
proves nothing about the exe it produced, so judge the artifact itself, printing no value:
`pwsh -NoProfile -File scripts\Test-DriveClientArtifact.ps1 -Path <exe, folder, .zip or .msix>[,..]` (`-Expect
Unconfigured` for a build without the client, `-CompareEnvironment` to require the pair of the owner's shell;
an Inno setup is compressed - install it and name the installed folder). For a local diagnostic run without a
configured build, `pwsh -NoProfile -File scripts\Start-ShareManagerWithDriveClient.ps1` asks for both values
without echo and starts one fresh Share Manager with them in its own environment only; it refuses while
another Share Manager runs, the tray one included, because a new launch would hand over to it.

### Чек-лист релиза (что нельзя забыть)

**A. Документация и сайт (до тега):**
- [ ] **Release ledger (`RELEASE-LEDGER` 0.1):** run `pwsh -NoProfile -File scripts/harness.ps1 releases/release-ledger probe` and `... show` to confirm the candidate version is strictly newer than every live or in-flight version across `github`, `winget`, `installer`, `msstore`, `winget-server`, and `installer-server`.
- [ ] **Contracts first (L0323, owner order 2026-11-15):** before the version is cut, repeat the contract catch-up for the registry rows of the repository key `fms-lite` (`contract-lag.ps1 -Product fms-lite`); the steps and the done condition are in local `.claude/rules/build-release.md` "Contract catch-up". The release is not cut on a `behind`, `partial`, `pending` or `unparsed` row without a dated reason in the row.
- [ ] Обновлены `README.md`, `README_RU.md`, `README_UK.md` если менялись фичи.
- [ ] Обновлён сайт [site/index.html](../../site/index.html) / [docs/privacy.html](../privacy.html) по контенту.
      Версию руками НЕ править: её, ссылки на ассеты, `.sha256` и дату рисует `scripts/Set-ReleaseManifest.ps1`
      после публикации релиза (пункт B); рядом с каждой версионной ссылкой остаётся `/releases/latest`.
- [ ] `CLAUDE.md` отражает изменения архитектуры (если были).
- [ ] A page, asset or screenshot that a served page refers to is declared in `scripts/site-served.json`: run
      `pwsh -NoProfile -File scripts/Build-SiteArtifact.ps1 -OutDir temp/site-artifact -Clean` (about 4 s; exit 0 means
      every local reference resolves inside the artifact; `-ReportUnreferenced` lists served files nothing refers to).
- [ ] **One-time, the owner, at the first publish after ticket L0207:** switch the repository's Pages source to
      "GitHub Actions" (Settings > Pages > Build and deployment > Source) BEFORE the push of `main` below. The site is
      no longer the repository root: `.github/workflows/pages.yml` deploys the artifact that
      `scripts/Build-SiteArtifact.ps1` assembles from `scripts/site-served.json`, so no executable, `payload/`,
      `exchange-server/`, `.scratchpad/`, `.claude/` or vendored `lua/` page is published. Until the switch the branch
      deploy keeps serving the root and the deploy job of that workflow fails after its build job. After the push,
      check that the "Pages" run is green and that `/exchange-server/fms-exchange-server.exe` answers 404 on the site.
- [ ] Всё закоммичено и запушено в `main` (бесплатно).

**B. Сборка и публикация на GitHub (тег):**
- [ ] `.\scripts\Release.ps1 -Push` - создаёт тег `vYY.M.D.HHmm` и пушит его.
- [ ] Workflow сам ставит .NET 10 SDK (`setup-dotnet`), собирает msbuild-ом x86-вьюер и делает
      **свои** `dotnet publish` мейнлайна и Companion, после чего стейджит в пакет **оба** exe.
      Версия из тега пробрасывается в publish через `-p:ReleaseVersion=`.
- [ ] Шлюз сервера обмена: `INCLUDE_EXCHANGE` в `release.yml` по-прежнему `'false'` (до рунга 2). Новых ассетов
      компонент не добавляет - он едет внутри существующих установщиков и ZIP (Q141-1).
- [ ] GitHub Actions собрал Release и приложил **6 ассетов**: `setup.exe`, `.zip`,
      `server-setup.exe` и три `.sha256`.
      Следить: https://github.com/SerZhyAle/FastMediaSorter_Lite/actions
- [ ] Сайт: `pwsh -NoProfile -File scripts/Set-ReleaseManifest.ps1 -Version <версия>` - пишет
      `scripts/release-manifest.json` из опубликованного релиза (черновик и релиз без любого из шести ассетов
      отклоняются), фиксирует `github` как `live` в `dev/releases/` и перерисовывает страницы; затем коммит и пуш сайта в `main`. Пропущенный шаг ловит
      `scripts/Build-SitePages.ps1 -Check`, проверка 6, когда манифест отстаёт от CHANGELOG на два раздела. После деплоя сайта прогнать `pwsh -NoProfile -File scripts/harness.ps1 releases/release-ledger probe`, чтобы зафиксировать `installer` и `installer-server` как `live`.

**C. winget (после того как GitHub release готов) - два независимых пакета:**
- [ ] Манифест указывает на Inno **`setup.exe`** напрямую (`InstallerType: inno`), без зависимостей,
      без `Scope`. Подробности и грабли - `SPECIFICATION_WINGET_PUBLISHING.md` (local specification).
- [ ] PR в `microsoft/winget-pkgs` для `SerZhyAle.FastMediaSorter` обновлён на новую версию + SHA256.
- [ ] Отдельный PR для `SerZhyAle.FastMediaSorter.Server` (манифесты -
      [publishing/winget/server/](../../publishing/winget/server)) на `server-setup.exe` + его SHA256.
      Здесь `Scope: machine` и `MinimumOSVersion` **объявлены** - в обычном пакете их быть не должно,
      причины у обоих отличий разные и расписаны в комментариях манифеста.
- [ ] Описание обоих PR заполнено через `gh pr edit` - пустое описание не оставляем.
- [ ] Release ledger: record `winget` (`publish -Key winget -Version <версия> -State submitted -Ref PR#<n> -Url <pr-url>`) and `winget-server` (`-Key winget-server ...`), then confirm `live` via `scripts/harness.ps1 releases/release-ledger probe` after merge.

**D. Microsoft Store (MSIX, опционально, не блокирует A-C):**
- [ ] `cd publishing\msix; .\build-msix.ps1 -ReleaseVersion <тег без v> -IdentityName "<имя из Partner Center>"`
      (БЕЗ `-SelfSign` для Store). `-ReleaseVersion` обязателен: без него пакет получает текущую минуту,
      и версия MSIX не совпадает ни с одним артефактом этого релиза на GitHub/winget.
      Пакет **только x64 и только мейнлайн**: скрипт сам публикует модерн-проект, а
      `FastMediaSorter_x86.exe` из стейджа исключается.
- [ ] Сборка сама читает упакованный архив обратно - до подписи и до того, как файл предложен:
      [scripts/Test-ArtifactVersion.ps1](../../scripts/Test-ArtifactVersion.ps1) `-Msix` (версия Identity против
      ремапа штампа, числом) и [scripts/Test-WindowsStoreConformance.ps1](../../scripts/Test-WindowsStoreConformance.ps1)
      (правила 1-5 и 17 `WINDOWS-STORE`: идентичность, нет `AppxSignature.p7x`, уведомления, декларации
      контейнера, `runFullTrust`). Если любая из проверок красная, пакет удаляется и сборка останавливается:
      красного пакета в `dist\` не остаётся.
- [ ] Загрузить unsigned `.msix` в Partner Center (Microsoft подпишет сам) и записать `pwsh -NoProfile -File scripts/harness.ps1 releases/release-ledger publish -Key msstore -Version <msix-version> -State submitted` (затем перевести в `live` через `probe` после сертификации).
- [ ] Store - **только пользовательская редакция**. Серверную туда не грузим никогда: она регистрирует
      службу, а установка службы из пакета Store запрещена политикой и инвариантом самой фичи.
      Текст листинга это и говорит - источник правки один,
      `publishing/store/listingData.csv`.
- [ ] Полный плейбук: [STORE_PUBLISHING.md](STORE_PUBLISHING.md), [publishing/msix/README.md](../../publishing/msix/README.md),
      промпт-памятка `publishing/store/STORE_PUBLISHING_PROMPT.md`.

**E. Серверная редакция - проверка на живой машине (до тега, в изолированной VM):**
- [ ] Матрица из девяти пунктов в
      [SERVER_EDITION_BUILD_AND_TEST.md](SERVER_EDITION_BUILD_AND_TEST.md#the-verification-matrix).
      Ключевые и не проверяемые на рабочем ПК: перезагрузка **без входа в систему**, миграция
      User -> Server и обратно с сохранением отпечатка ключа узла, **обновление поверх реальной
      прошлой установки** (а не только чистая) и удаление без осиротевшей регистрации в SCM.

### Чего ещё никто не проверял (честно)

Раскладка "два exe" уехала двумя релизами по тегу (26.7.23 и 26.7.29), так что сам workflow
проверен. **Не подтверждено на живую** по-прежнему:
- [ ] установка **с правами админа** (elevated install) обычной редакции;
- [ ] ветка Win7/8.1 в инсталляторе (`UseModernExe = False`): ярлык/ассоциации на
      `FastMediaSorter_x86.exe` на настоящей старой ОС;
- [ ] серверная редакция целиком - её первый релиз по тегу ещё не гонялся, а шаг
      "Build Server edition installer" в workflow ни разу не выполнялся на раннере
      (локально собирается, см. пре-флайт выше);
- [ ] пункты матрицы серверной редакции, кроме тех, что закрыты на рабочей машине.

Это не "сломано", это "не проверено". Первый релиз с серверной редакцией стоит вести с оглядкой
на эти пункты.

---

## Кратко

| | Сборка | Релиз |
| --- | --- | --- |
| Где | локально | GitHub + winget + Store |
| Команда | `.\build.ps1` | `.\scripts\Release.ps1 -Push` |
| Что на выходе | оба вьюера в `bin\Release` + Companion + `dist\` с обоими setup.exe | setup.exe + zip + server-setup.exe + три `.sha256` в GitHub Release |
| Тег `v*` | нет | да (это и есть триггер) |
| Стоимость Actions | **$0** | платные минуты (~1 Windows-job на тег) |
| Триггер CI | - | push тега `vYY.M.D.HHmm` |
