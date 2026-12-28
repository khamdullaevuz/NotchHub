using NotchHub;
using System.Text.Json;

var failed = 0;
void Check(string name, bool ok) { Console.WriteLine((ok ? "OK    " : "XATO  ") + name); if (!ok) failed++; }

var dir = Directory.CreateTempSubdirectory("notchhub-test").FullName;
try
{
    Store.Init(dir); Settings.Load(); ClipStore.Start(); ShelfStore.Start();
    Check("birinchi ishga tushish aniqlanadi", Settings.FirstRun);

    // Clipboard
    ClipStore.Add(ClipItem.OfText("bir")); ClipStore.Add(ClipItem.OfText("ikki")); ClipStore.Add(ClipItem.OfText("bir"));
    Check("takror nusxa tepaga chiqadi", ClipStore.Items.Count == 2 && ClipStore.Items[0].Text == "bir");
    ClipStore.TogglePin(ClipStore.Items[1]);
    for (var i = 0; i < 250; i++) ClipStore.Add(ClipItem.OfText("matn " + i));
    Check("200 ta chegara, qadalgani qoladi", ClipStore.Items.Count == 201 && ClipStore.Items.Any(i => i.Text == "ikki"));
    Check("qadalgani birinchi", ClipStore.Find("", null)[0].Text == "ikki");
    Check("qidiruv", ClipStore.Find("MATN 249", null).Count == 1 && ClipStore.Find("", ClipKind.Image).Count == 0);
    var files = ClipItem.OfFiles([@"C:\a\Hisobot.txt", @"C:\a\b.png"]);
    Check("fayl nomi", files.Preview == "Hisobot.txt va yana 1 ta" && ClipItem.NameOf(@"D:\") == "D:");
    Check("havola", ClipItem.OfText("https://a.b/c").IsLink && !ClipItem.OfText("https://a b").IsLink);
    ClipStore.Flush();   // the clean-up of earlier writes must not meet the files made below
    var orphan = Path.Combine(ClipStore.ImageFolder, "eski.png"); var fresh = Path.Combine(ClipStore.ImageFolder, "yangi.png");
    File.WriteAllText(orphan, ""); File.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddMinutes(-1)); File.WriteAllText(fresh, "");
    ClipStore.Save(); ClipStore.Flush();
    Check("egasiz rasm o'chadi, yangisi qoladi", !File.Exists(orphan) && File.Exists(fresh));
    ClipStore.Start();
    Check("tarix qayta ochiladi", ClipStore.Items.Count == 201 && ClipStore.Items.Count(i => i.Pinned) == 1);
    ClipStore.Clear(); Check("tozalash qadalganni saqlaydi", ClipStore.Items.Count == 1);
    Settings.Current.PersistClipboard = false; ClipStore.Save(); ClipStore.Flush();
    Check("diskda saqlash o'chirilsa fayl yo'qoladi", !File.Exists(Store.At("clipboard.json")));

    // Shelf
    var original = Path.Combine(dir, "asl.txt"); File.WriteAllText(original, "x");
    ShelfStore.Add([original, original]); Check("fayl bir marta qo'shiladi", ShelfStore.Items.Count == 1);
    Settings.Load(); ShelfStore.Start(); Check("fayllar ro'yxati saqlanadi", ShelfStore.Items.Count == 1 && !Settings.FirstRun);
    ShelfStore.Remove(original); Check("asl fayl o'chmaydi", ShelfStore.Items.Count == 0 && File.Exists(original));
    var pic = ShelfStore.PathForPicture(@"..\..\yomon:nom.png")!; File.WriteAllText(pic, "");
    Check("tashlangan rasm o'z papkamizda", Path.GetDirectoryName(pic) == ShelfStore.DropFolder && ShelfStore.PathForPicture("a.exe") is null);
    ShelfStore.Add([pic]); ShelfStore.Clear(); Check("tashlangan rasm tozalanadi", !File.Exists(pic));

    // Timer
    Check("vaqt ko'rinishi", TimerModel.Format(59.2) == "1:00" && TimerModel.Format(3661, false) == "1:01:01");
    var done = 0; TimerModel.Done += () => done++;
    TimerModel.SetSeconds(0.3); TimerModel.Toggle(); await Task.Delay(100); TimerModel.Toggle(); await Task.Delay(500);
    Check("pauza to'xtatadi", done == 0 && TimerModel.Remaining is > 0.05 and < 0.25);
    TimerModel.Toggle(); await Task.Delay(700); Check("taymer bir marta tugaydi", done == 1 && TimerModel.Finished);

    // Weather: the live service and its real answer
    var got = new TaskCompletionSource(); Weather.Changed += () => got.TrySetResult();
    Weather.Refresh(); await Task.WhenAny(got.Task, Task.Delay(25000));
    var w = Weather.Now;
    Check("ob-havo", w is { Hours.Count: 6, Days.Count: 6 } && w.Days[0].Label == "Bugun");
    if (w is not null) Console.WriteLine($"      {w.Temp}° {w.Summary} {string.Join(" ", w.Hours.Select(h => h.Label))} {string.Join(" ", w.Days.Select(d => d.Label))}");
    got = new(); Weather.Search("Samarkand"); await Task.WhenAny(got.Task, Task.Delay(25000));
    Check("shahar qidirish", Weather.Results.Count > 0 && Weather.Results[0].Region == "Uzbekistan");
    Console.WriteLine("      " + string.Join("; ", Weather.Results.Select(c => $"{c.Name}, {c.Region}")));
    using var empty = JsonDocument.Parse("{}"); Check("shahar topilmasa bo'sh", Weather.ParseCities(empty.RootElement).Count == 0);
}
finally { ClipStore.Flush(); Directory.Delete(dir, true); }
Console.WriteLine(failed == 0 ? "Hammasi o'tdi" : $"{failed} ta xato");
return failed == 0 ? 0 : 1;
