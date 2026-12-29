<p align="center"><img src="docs/icon.png" width="128" alt="NotchHub logosi"></p>

# NotchHub

MacBook notchida ishlaydigan ko'p funksiyali panel. Sichqonchani notchga olib boring, panel ochiladi. Windows versiyasi ham bor: panel ekranning tepa chetidan tushadi.

![Bosh sahifa](docs/home.png)

## Imkoniyatlar

- **Musiqa:** ijro etilayotgan qo'shiq, albom rasmi, boshqaruv tugmalari
- **Clipboard:** nusxalangan matn, rasm va fayllar tarixi, qidiruv, qadab qo'yish
- **Fayllar:** faylni notchga tashlang, keyin kerakli joyga sudrab olib chiqing yoki AirDrop qiling
- **Boshqalar:** kalendar, taymer va sekundomer, ob-havo, eslatma, tizim holati, kamera-ko'zgu

| Clipboard | Fayllar |
|---|---|
| ![Clipboard](docs/clipboard.png) | ![Fayllar](docs/files.png) |

## O'rnatish (macOS)

Tayyor ilovani [Releases](https://github.com/khamdullaevuz/NotchHub/releases/latest) sahifasidan yuklab oling (Apple Silicon, macOS 14+). Birinchi ochishda macOS bloklasa: **System Settings › Privacy & Security › Open Anyway**.

### Manba koddan yig'ish

Xcode shart emas, Command Line Tools yetadi (`xcode-select --install`).

```bash
./build.sh
ditto build/NotchHub.app /Applications/NotchHub.app
open /Applications/NotchHub.app
```

Tezkor tugmalar: `⌃⌥V` clipboard, `⌃⌥N` bosh sahifa, `Esc` yopish.

## Windows

Windows 10 (2004) va yangiroq. `NotchHub.exe` bitta fayl, o'rnatish shart emas: istalgan papkaga qo'yib oching. Imzolanmagani uchun SmartScreen ogohlantirsa: **More info › Run anyway**.

- **Ochish:** sichqonchani ekran tepasining o'rtasiga olib borib, chorak soniya turing yoki faylni o'sha yerga sudrang. `Ctrl+Alt+V` clipboard, `Ctrl+Alt+N` bosh sahifa, `Esc` yopish.
- Yopiq paytda ekranda hech narsa turmaydi, tepadagi tugma va tablar bosiladigan bo'lib qoladi. To'liq ekranli o'yin va videoda ochilmaydi.
- Ikonkasi yo'q. Panelni topolmasangiz, `NotchHub.exe`ni yana bir marta oching. Chiqish: Sozlamalar › Ilovadan chiqish.
- Mac'dan farqi: AirDrop o'rnida Windows'ning "Ulashish" oynasi. Kalendar faqat sanalarni ko'rsatadi, chunki Windows tadbirlarni oddiy ilovalarga bermaydi.

Yig'ish (.NET SDK 8 yoki yangiroq, Mac'da ham yig'iladi):

```bash
dotnet publish Windows/NotchHub.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build/windows
```

## Maxfiylik

- Clipboard tarixi faqat shu kompyuterda, `~/Library/Application Support/NotchHub` (Windows'da `%LOCALAPPDATA%\NotchHub`) ichida **shifrlanmagan** holda saqlanadi. Sozlamalarda o'chirsa bo'ladi. Parol menejerlari maxfiy deb belgilagan nusxalar yozilmaydi.
- Ob-havo uchun [open-meteo.com](https://open-meteo.com) ga shahar koordinatasi, shahar qidirilganda esa yozilgan nom yuboriladi. Boshqa hech narsa yuborilmaydi.

## Kod tuzilishi

- `Sources/Notch.swift`: oyna, ochilish va yopilish
- `Sources/Views.swift`: barcha bo'limlar interfeysi
- `Sources/Clipboard.swift`, `Shelf.swift`, `Media.swift`, `Tools.swift`, `Mirror.swift`: funksiyalar
- `Bridge/`: ijro etilayotgan musiqani o'qish. Apple'ning yopiq MediaRemote API'sidan foydalanadi, macOS yangilanganda buzilishi mumkin.
- `Icon/make-icon.swift`: logo. Tahrirlagach `swift Icon/make-icon.swift`ni ishga tushiring.
- `Windows/`: Windows versiyasi (C#, WPF). `Core/` umumiy mantiq, `System/` Windows xizmatlari, `UI/` oyna va bo'limlar.

Windows sinovi: `dotnet run --project Windows/Tests` istalgan tizimda ishlaydi. To'liq sinovni GitHub Actions haqiqiy Windows ish stolida o'tkazadi (`windows.yml`).

macOS sinovi: `./build.sh debug /tmp/nh && mkdir -p /tmp/nh-out && open -n /tmp/nh/NotchHub.app --args --selftest /tmp/nh-out`. Natija `/tmp/nh-out/results.txt`da. Musiqa bandlari o'tishi uchun maxsus sinov pleyeri kerak.

## Yangi reliz

`Info.plist` va `Windows/NotchHub.csproj`dagi versiyani (ikkalasi bir xil bo'lsin) hamda `.github/release-notes.md`ni yangilang, commit qiling, `git push origin main` qiling, keyin tagni alohida yuboring: `git tag v1.1.1 && git push origin v1.1.1`. Qolganini GitHub Actions bajaradi.

## Litsenziya

[MIT](LICENSE)
