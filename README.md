<p align="center"><img src="docs/icon.png" width="128" alt="NotchHub logosi"></p>

# NotchHub

MacBook notchida ishlaydigan ko'p funksiyali panel. Sichqonchani notchga olib boring, panel ochiladi.

![Bosh sahifa](docs/home.png)

## Imkoniyatlar

- **Musiqa:** ijro etilayotgan qo'shiq, albom rasmi, boshqaruv tugmalari
- **Clipboard:** nusxalangan matn, rasm va fayllar tarixi, qidiruv, qadab qo'yish
- **Fayllar:** faylni notchga tashlang, keyin kerakli joyga sudrab olib chiqing yoki AirDrop qiling
- **Boshqalar:** kalendar, taymer va sekundomer, ob-havo, eslatma, tizim holati, kamera-ko'zgu

| Clipboard | Fayllar |
|---|---|
| ![Clipboard](docs/clipboard.png) | ![Fayllar](docs/files.png) |

## O'rnatish

Tayyor ilovani [Releases](https://github.com/khamdullaevuz/NotchHub/releases/latest) sahifasidan yuklab oling (Apple Silicon, macOS 14+). Birinchi ochishda macOS bloklasa: **System Settings › Privacy & Security › Open Anyway**.

### Manba koddan yig'ish

Xcode shart emas, Command Line Tools yetadi (`xcode-select --install`).

```bash
./build.sh
ditto build/NotchHub.app /Applications/NotchHub.app
open /Applications/NotchHub.app
```

Tezkor tugmalar: `⌃⌥V` clipboard, `⌃⌥N` bosh sahifa, `Esc` yopish.

## Maxfiylik

- Clipboard tarixi faqat shu kompyuterda, `~/Library/Application Support/NotchHub` ichida **shifrlanmagan** holda saqlanadi. Sozlamalarda o'chirsa bo'ladi. Parol menejerlari maxfiy deb belgilagan nusxalar yozilmaydi.
- Ob-havo uchun [open-meteo.com](https://open-meteo.com) ga shahar koordinatasi, shahar qidirilganda esa yozilgan nom yuboriladi. Boshqa hech narsa yuborilmaydi.

## Kod tuzilishi

- `Sources/Notch.swift`: oyna, ochilish va yopilish
- `Sources/Views.swift`: barcha bo'limlar interfeysi
- `Sources/Clipboard.swift`, `Shelf.swift`, `Media.swift`, `Tools.swift`, `Mirror.swift`: funksiyalar
- `Bridge/`: ijro etilayotgan musiqani o'qish. Apple'ning yopiq MediaRemote API'sidan foydalanadi, macOS yangilanganda buzilishi mumkin.
- `Icon/make-icon.swift`: logo. Tahrirlagach `swift Icon/make-icon.swift`ni ishga tushiring.

Sinov: `./build.sh debug /tmp/nh && mkdir -p /tmp/nh-out && open -n /tmp/nh/NotchHub.app --args --selftest /tmp/nh-out`. Natija `/tmp/nh-out/results.txt`da. Musiqa bandlari o'tishi uchun maxsus sinov pleyeri kerak.

## Yangi reliz

`Info.plist`dagi versiyani va `.github/release-notes.md`ni yangilang, commit qiling, `git push origin main` qiling, keyin tagni alohida yuboring: `git tag v1.0.2 && git push origin v1.0.2`. Qolganini GitHub Actions bajaradi.

## Litsenziya

[MIT](LICENSE)
