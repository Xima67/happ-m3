# Happ M3
https://t.me/happm3 -тгк канал проекта подписывайтесь

VPN-клиент в стиле Material 3 для Android, Windows и Linux на базе ядра Xray.

## Возможности

- Протоколы VLESS (включая Reality), VMess, Trojan и Shadowsocks.
- Импорт серверов по ссылкам и подпискам (base64-список или список ссылок).
- Автообновление серверов из подписки при входе в приложение (Android, Windows и Linux).
- Проверка задержки серверов и сортировка по имени или пингу на Android, Windows и Linux.
- Падающий снег на фоне на всех платформах: на Android и Windows — в составе интерфейса, на Linux — в окне Avalonia; цвет снежинок подстраивается под светлую и тёмную тему.
- Material 3: светлая и тёмная тема, динамические цвета Android 12+, выбор акцентного цвета.
- Linux-версия на Avalonia (.NET 10): общее с Windows ядро HappM3.Core, режимы TUN (весь трафик системы через туннель Xray) и локального прокси (SOCKS5 10808 / HTTP 10809), проверка пинга, подписки и настройки темы; PKGBUILD для Arch Linux настраивает capabilities для TUN автоматически.
- Жидкое стекло в стиле iOS 26 на Android: полупрозрачные карточки и капсулы, блики по краям, плавающая нижняя панель вкладок и размытый фон; включается и выключается в настройках (включено по умолчанию).
- Кнопка подключения на главном экране расположена внизу и оформлена как плавающая стеклянная кнопка с таймером соединения.
- Собственный фон приложения из галереи (Android); размытая версия фона готовится один раз и кэшируется, чтобы интерфейс не лагал.
- Фиолетовая адаптивная иконка Android с белой H, как в Windows-версии, и оптимизации для быстрой работы на телефонах.
- OTA-обновления Android: проверка по `update.json` или прямой ссылке на APK, проверка SHA-256, установка через FileProvider. Автопроверка выполняется при запуске и возврате в приложение, новая сборка автоматически скачивается и передаётся системному установщику.
- Windows-версия на WPF (.NET 10): то же ядро Xray, системный прокси, установщик и OTA-обновления.
- OTA-обновления Windows: автопроверка `windows-update.json`, загрузка установщика, проверка SHA-256, тихая установка и перезапуск приложения.
- Плавные переходы между экранами в Windows и свайпы между вкладками на Android.

## Структура

- `app/` — Android-приложение (Kotlin, Jetpack Compose, Material 3).
- `windows/HappM3/` — WPF-клиент для Windows.
- `windows/HappM3.Core/` — общая логика (мультитаргет `net10.0-windows;net10.0`): парсинг ссылок, генерация конфигурации Xray, настройки; используется Windows- и Linux-клиентами.
- `linux/HappM3.Linux/` — клиент для Linux на Avalonia (.NET 10).
- `linux/packaging/happm3.desktop` — ярлык рабочего стола для Linux.
- `packaging/arch/PKGBUILD` — пакет `happm3-bin` для Arch Linux (устанавливает TUN-capabilities на ядро Xray).
- `windows/HappM3.SelfTest/` — самопроверки парсера и конфигурации.
- `windows/HappM3.Setup/` и `windows/make-setup.ps1` — установщик Windows.
- `windows/samples/` — примеры конфигураций Xray для отладки.
- `tools/publish-release.ps1` — сборка и публикация новой версии на GitHub.

## Сборка Android

Требования: JDK 17, Android SDK (platform 35, build-tools), Gradle 8.11+.

1. Создайте `local.properties` с путём к SDK: `sdk.dir=C\:\\Android`.
2. Положите `libv2ray.aar` в `app/libs/`.
3. Выполните `gradle :app:assembleRelease` (или `gradlew` при наличии обёртки).

APK появится в `app/build/outputs/apk/release/app-release.apk`. Release-сборка оптимизирована R8 и подписана debug-ключом для совместимости автообновления.

## Сборка Windows

Требования: .NET SDK 10 для Windows.

1. Положите в `windows/HappM3/Assets/` файлы `xray.exe`, `wintun.dll`, `geoip.dat`, `geosite.dat`.
2. Соберите приложение: `dotnet publish windows/HappM3/HappM3.csproj -c Release -r win-x64 -o windows/release`.
3. Соберите установщик: `powershell -ExecutionPolicy Bypass -File windows/make-setup.ps1`.

## Сборка Linux

Требования: .NET SDK 10 (сборка возможна и на Windows/Linux).

1. Положите в `linux/HappM3.Linux/Assets/` файлы `xray` (Linux-бинарник Xray-core с поддержкой TUN, например из `Xray-linux-64.zip`), `geoip.dat`, `geosite.dat`.
2. Опубликуйте приложение:
   `dotnet publish linux/HappM3.Linux/HappM3.Linux.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o linux/publish`
3. Рядом с бинарником `HappM3` должна лежать папка `core/` с `xray`, `geoip.dat`, `geosite.dat` (публикация копирует её автоматически).
4. Запустите `./HappM3`. Для режима TUN ядру нужны права: либо пакет Arch Linux, либо `sudo setcap cap_net_admin,cap_net_raw+ep /путь/к/core/xray` (или запуск от root). Без них доступен режим «Локальный прокси»: SOCKS5 `127.0.0.1:10808`, HTTP `127.0.0.1:10809`.

Настройки и серверы Linux-версия хранит в `~/.config/HappM3`, рабочие файлы ядра — в `~/.local/share/HappM3`.

### Arch Linux

В релизе публикуется готовый архив `HappM3-Linux-x64.tar.gz` и файл `PKGBUILD`. Сборка пакета:

```bash
git clone https://github.com/Xima67/happ-m3.git
cd happ-m3/packaging/arch
makepkg -si
```

Либо скачайте `PKGBUILD` из последнего релиза. Пакет `happm3-bin` устанавливает приложение в `/opt/happm3`, ярлык и иконку, а также выставляет `cap_net_admin,cap_net_raw` на `/opt/happm3/core/xray`, поэтому режим TUN работает без запуска от root. Для портативного архива выполните `chmod +x HappM3 core/xray`.

## Обновления Android

В настройках приложения уже указан адрес манифеста обновлений GitHub Pages: `https://xima67.github.io/happ-m3/update.json`. Его можно заменить на свой `update.json` или прямую ссылку на APK. Пример `update.json`:

```json
{
  "versionCode": 11,
  "versionName": "1.5.1",
  "apkUrl": "HappM3.apk",
  "sha256": "0123456789abcdef...",
  "notes": "Что нового"
}
```

`apkUrl` может быть абсолютным или относительным от адреса манифеста. Приложение сверяет `versionCode`, скачивает APK, проверяет SHA-256 и запускает системный установщик. Если `autoCheckUpdates` включён (по умолчанию), проверка происходит при запуске и возврате в приложение; найденное обновление скачивается автоматически. Android всё равно запрашивает подтверждение установки и разрешение на установку из неизвестных источников.

## Обновления Windows

Windows-приложение проверяет манифест `https://xima67.github.io/happ-m3/windows-update.json`. Если версия в манифесте выше установленной, установщик скачивается в `%LOCALAPPDATA%\HappM3\updates`, сверяется по SHA-256 и устанавливается в текущую папку приложения. Приложение закрывается, установщик запускается в тихом режиме (`/S /NOLAUNCH`), после чего Happ M3 запускается заново. Прогресс и кнопки «Проверить», «Скачать», «Установить» находятся в разделе «Обновления» настроек.

Пример `windows-update.json`:

```json
{
  "version": "1.5.1",
  "setupUrl": "https://github.com/Xima67/happ-m3/releases/download/v1.5.1/HappM3-Setup.exe",
  "sha256": "0123456789abcdef...",
  "size": 83648285,
  "releaseUrl": "https://github.com/Xima67/happ-m3/releases/tag/v1.5.1",
  "notes": "Что нового"
}
```

Первая версия с OTA устанавливается вручную — приложение 1.0.0 ещё не умеет обновлять себя. Автопроверку можно отключить в настройках.

## Публикация новой сборки

Скрипт `tools/publish-release.ps1` автоматизирует выпуск: увеличивает версию Android, Windows и Linux (по умолчанию следующий minor и `versionCode + 1`), запускает тесты и сборку APK, собирает Windows-приложение с установщиком и Linux-приложение (`dotnet publish -r linux-x64`, self-contained single-file) в архив `HappM3-Linux-x64.tar.gz`, обновляет `packaging/arch/PKGBUILD` (версия и SHA-256 архива), коммитит и отправляет исходники в `main`, создаёт GitHub Release с тегом `v<версия>`, загружает `HappM3.apk`, `HappM3-Setup.exe`, `HappM3-Linux-x64.tar.gz` и `PKGBUILD`, затем обновляет `docs/update.json` и `docs/windows-update.json` на GitHub Pages и проверяет оба манифеста.

```powershell
powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1
powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1 -Version 1.2.1 -Notes "Исправления"
```

Нужны JDK 17, Gradle 8.11+, Android SDK 35, .NET SDK 10, Git и токен GitHub с правами `repo`. Токен берётся из переменной `GITHUB_TOKEN` или из Windows Credential Manager (цель `GitHub - https://api.github.com/Xima67`). Пути к инструментам можно переопределить переменными `JAVA_HOME`, `GRADLE_USER_HOME`, `ANDROID_HOME`, `GRADLE_BIN`, `GIT_EXE`, `DOTNET_EXE`. Для повторной публикации уже собранных APK и установщика используйте `-SkipBuild`.

## Примечания

- Бинарные зависимости и готовые сборки (APK, EXE, установщик, Linux-архив) в репозиторий не включены.
- В Linux-версии системный прокси не меняется: в режиме локального прокси укажите SOCKS5/HTTP вручную; в режиме TUN маршрут по умолчанию (IPv4 и IPv6) и DNS направляются через Xray.
- Проект использует сторонние компоненты Xray-core, libv2ray и Wintun; при распространении соблюдайте их лицензии.
  