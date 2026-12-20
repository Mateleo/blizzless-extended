# İnceleme Notları: Sarı Orb, DH Drop Table ve Yaratık Hedef Alma

Tarih: 2026-12-20  
Dal: `feat/live-mods-and-loot-parity`

Bu dosya adım adım ilerlerken bulguları, kaynak satırları ve önerilen düzeltmeleri takip etmek için tutulmaktadır.

---

## 1. Normal Yaratıklardan Sarı Orb Düşmesi

### Bulgular
İki ayrı mekanizma sarı/altın orb düşürüyor:

1. **Rift Progress Orb (`p1_normal_rifts_Orb` / `p1_tiered_rifts_Orb`) — ASIL HATA**
   - `DeathPayload.cs:712`:
     ```csharp
     if (Target.Quality > 1 || FastRandom.Instance.Chance(GameModsConfig.Instance.NephalemRift.OrbsChance))
     ```
   - `GameModsConfig.cs:114` varsayılan değeri `0f` olmasına rağmen, `src/DiIiS-NA/config.mods.json:104` içinde **`"OrbsChance": 2.0`** ayarlı.
   - `FastRandom.Chance(float)` `0..100` ölçeğinde çalışıyor (`Next(100) < successPercentage`), yani her normal yaratıkta `%2` ihtimalle Rift Progress Orb düşüyor.
   - Normal yaratıklardan Rift Progress Orb **asla** düşmemeli; `config.mods.json` içinde `"OrbsChance": 0.0` yapılmalı.
   - Ayrıca `DeathPayload.cs:715`: `var orbs = Target.Quality + 1;` (normal yaratıkta `1` orb atıyor ve `RandomHelper.NextDouble() * 30f` ile uzağa fırlatıyor).

2. **Nephalem Glory (`PowerGlobe_v2_x1_NoFlippy`)**
   - `DeathPayload.cs:918-924`: `int chance = 2;` → `FastRandom.Instance.Next(1, 100) < chance` (fiilen `%1`, çünkü `Next(1, 100)` `1..99` döndürür).
   - PC canlı sürümünde Nephalem Glory küresi sarı/altın görünür (hız + küçük zincir hasarı verir). Konsol/Switch'teki 2× hasar mekaniğinden farklıdır.

3. **Bonus Bulgu (Çift Gem Drop)**
   - `DeathPayload.cs:934-939`: `SpawnRandomGem` (`0.04` şans) iki kez alt alta yazılmış (muhtemelen kopyala-yapıştır hatası).

### Önerilen Adım 1 Düzeltmesi
- `config.mods.json`: `"NephalemRift.OrbsChance": 0.0` (canlı yenileme sayesinde anında devreye girer).
- İsteğe bağlı: `DeathPayload.cs:938-939` çift `SpawnRandomGem` satırını temizlemek.

---

## 2. Demon Hunter (DH) Drop Table Kontrolü

### Bulgular
- `ItemGenerator.cs:1126-1147`:
  ```csharp
  DropTableClasses = { DemonHunter, Barbarian, Wizard, WitchDoctor, Monk, Crusader, Necromancer };
  DropsFor(def, toonClass) => def.Massive0[1 + Array.IndexOf(DropTableClasses, toonClass)] != 0;
  ```
- `GameBalance.cs:517`: `Massive0` offset `964`'te 9 adet `int32` okur (`[0]` = ağırlık, `[1..7]` = sınıf bayrakları). DH için `[1]` indeksi kullanılır.
- `ItemGenerator.cs:1255`:
  ```csharp
  && UniqueItems.UniqueItemStats.ContainsKey(def.Hash)
  ```
  - **Risk:** `UniqueItems.UniqueItemStats` sözlüğünde eksik olan herhangi bir DH legendary/set eşyası `DropWeight > 0` ve `Massive0[1] != 0` olsa bile **havuzdan sessizce elenir**.
- `SmartLootClass`: Oyuncunun sınıfı `%85`, diğer 6 sınıf `%15`.

### Önerilen Adım 2 Doğrulaması
- Sunucunun yüklediği PC 2.8.0 verilerinden DH (`Massive0[1] != 0 && Massive0[0] > 0`) eşya listesini döküp:
  1. `UniqueItems.UniqueItemStats` içinde eksik olan DH eşyası var mı?
  2. Switch 2.7.6 / Maxroll listesiyle birebir örtüşüyor mu (özellikle Marauder, UE, Shadow, Nat, GoD, Yang's Recurve, Dead Man's Legacy, Dawn, Karlei's Point, Holy Point Shot, Wraps of Clarity vb.)?

---

## 3. Yaratık Hedef Alma (Aggro / Targeting) Mantığı (`MonsterBrain.cs`)

### Tespit Edilen Sorunlar
1. **`PriorityTarget` hiç temizlenmiyor (`MonsterBrain.cs:164-165, 199`)**
   - `AttackedBy != null` olduğunda `PriorityTarget` atanıyor, ancak hedefin **ölü**, **loading**, **hayalet/invulnerable (`ActorGhostedBuff`)**, **farklı dünya (`World`)** veya **menzil dışı** olup olmadığı kontrol edilmiyor.
2. **`LookupRange` çok yüksek (`config.mods.json:61`)**
   - Kod varsayılanı `80f`, yorum `50`, `config.mods.json` ise **`100.0`**.
   - Canlı D3'te (PC ve Switch) normal yaratık aggro menzili yaklaşık **35–50 yard**.
3. **Kapı/barikatlar oyuncularla aynı öncelikte (`MonsterBrain.cs:185`)**
   - `DesctructibleLootContainer` (kapı/barikat) oyuncu/minion'dan 1 yard daha yakınsa yaratık oyuncuyu bırakıp kapıya vuruyor.
4. **Tepki gecikmesi yüksek (`MonsterBrain.cs:153, 161`)**
   - `_powerDelay = 1.0f` sabit; yaratıkların hedefe dönmesi/saldırması 1–2 saniye gecikebiliyor.
5. **Charmed/friendly yaratık kendi kendini hedefleyebiliyor (`MonsterBrain.cs:173-177`)**
   - `Team_Override == 1` iken `.Where(p => !p.Dead)` içinde `p != Body` kontrolü yok.
6. **Görünmezlik/hedeflenemezlik (Smoke Screen / Stealth / Untargetable) kontrolü eksik (`MonsterBrain.cs:181-187`)**
   - Özellikle **Demon Hunter'ın Smoke Screen** yeteneği sırasında yaratıklar hedef bırakmıyor olabilir.

### Önerilen Adım 3 Düzeltmesi
- `PriorityTarget` geçerlilik kontrolü (ölü/dünya/loading/ghosted/menzil dışı ise temizle).
- `Target` seçiminde öncelik sırası: `Player` / `Minion` / `Hireling` → en sonda `Door/Barricade`.
- `Team_Override == 1` için `monster != Body` filtresi.
- `config.mods.json`: `Monster.LookupRange` değerini `45.0`–`50.0` civarına çekmek (canlı yenilenir).
- İsteğe bağlı: `_powerDelay` tepki süresini düşürmek ve Switch 2.7.6 `MonsterBrain` / aggro menzilini doğrulamak.

---

## 4. Uygulanan Düzeltmeler & Sezon Altyapısı (Tamamlandı)

- **Sarı Orb & Çift Gem Drop:**
  - `src/DiIiS-NA/config.mods.json`: `NephalemRift.OrbsChance` `2.0` → `0.0` (canlı yenilendi).
  - `DeathPayload.cs`: Çift yazılmış `SpawnRandomGem` satırı kaldırıldı.
- **Yaratık Hedef Alma (`MonsterBrain.cs`):**
  - `PriorityTarget` ölü / farklı dünya / loading / ghosted / menzil dışı olduğunda temizleniyor.
  - `Player` / `Minion` / `Hireling` hedefleri `DesctructibleLootContainer` (kapı/barikat) önüne alındı.
  - `Team_Override == 1` için `p != Body` eklendi.
  - `config.mods.json`: `Monster.LookupRange` `100.0` → `45.0`.
- **Sezon Altyapısı (`d3hack` 1:1 Tema Haritası):**
  - Yeni dosya: `src/DiIiS-NA/D3-GameServer/GSSystem/GameSystem/SeasonThemes.cs` (Sezon 14–22 ve 24–37 haritası, `MapOnly` / `OverlayConfig` / `Disabled` modları, `AllowsSeasonThemeItem`, `ApplyPlayerAttributes`).
  - `GameModsConfig.cs` & `config.mods.json`: Canlı değiştirilebilir `Seasons` bölümü eklendi (varsayılan `Active: false`).
  - `ItemGenerator.cs`: `LegendaryPool` artık `0x4000000` bayraklı sezon eşyalarına sadece ilgili sezon teması aktifken izin veriyor.

---

## 5. Sezon 28 — Altar of Rites (DarkAlchemy) Bağlantısı

- `AltarOfRites.Load(player)` artık `SeasonThemes.ApplyPlayerAttributes(player)` çağırıyor (`Dark_Alchemy_Powers_Unlocked` dahil PC 2.8.0 bayrakları senkronlanır).
- `WorldGenerator.cs:679`: `Seasons.Active = true` iken Altar yalnızca `DarkAlchemy` teması aktifse yerleştirilir (`Seasons.Active = false` iken eski davranış korunur).
- `config.mods.json`: `Seasons.Active = true`, `SeasonNumber = 28`, `MapMode = "MapOnly"` olarak aktif edildi.
- **Sonraki eksik (Altar potion güçleri ve son düğüm):** Primordial Ashes (`CurrencyType = 21`) — Primal item salvage edildiğinde verilecek para birimi (`GameAccount` + `Inventory.CraftingCurrencies` + `AltarOfRites.Currencies[21]`).

---

## 6. Rift İçinde Myriam (Mystic) Spawnlanması

- **Neden:** Rift haritaları campaign scene/tileset'lerini yeniden kullanıyor; bazı scene'lerde kampanya NPC marker'ı (`_pt_mystic_novendor_nonglobalfollower`, `_pt_mystic_novendor`, `_pt_mystic`) bulunuyor. `Actor.OnReveal` (`Actor.cs:854-864`) Myriam'ı yalnızca 7 sabit kript dünyasında (`trdun_crypt_*`) gizliyordu; Rift dünyalarını kontrol etmiyordu.
- **Düzeltme:** `Actor.OnReveal` içinde `World.SNO == WorldOfPortalNephalem || World.SNO == WorldOfPortalNephalemSec` iken Myriam NPC aktörleri gizlendi.
- **Primordial Ashes (`CurrencyType = 21`) & Tam Altar Desteği (Tamamlandı):**
  - `DBGameAccount.cs`, `DBGameAccountMapper.cs`, `GameAccount.cs`: `PrimordialAshes` ve `HardPrimordialAshes` eklendi (`game_accounts` tablosuna `IF NOT EXISTS` ile eklendi).
  - `Inventory.cs` (`SalvageItem`): Legendary/Set salvage edildiğinde **normal → 1 Soul**, **Ancient → 3 Soul**, **Primal → 15 Soul + 55 Primordial Ashes** verir.
  - `Inventory.cs` (`UpdateCurrencies`): `CurrencyData` ID `21` istemciye gönderiliyor.
  - `AltarOfRites.cs`: `Currencies[PrimordialAshes]` bağlandı; 3 potion gücü ve son düğüm (29) artık tamamen açılabilir.

---

## 7. `Experience: 100000.0` ile 70 Olamama Sorunu (Çözüldü)

- **Kök Neden 1 — `int32` Overflow (`DeathPayload.cs:453`):**
  - `grantedExp = (int)(grantedExp * rangedPlayer.World.Game.XpModifier);`
  - `100000.0` çarpanıyla sonuç `int.MaxValue` üstüne taşıp negatif oluyor, `Math.Max(grantedExp, 1)` onu **`1` XP**'ye indiriyordu!
  - **Düzeltme:** `double` hesaplanıp `long` olarak `[1, 1_000_000_000_000]` aralığına clamp'lendi ve `UpdateExp(long)`'a doğrudan verildi.
- **Kök Neden 2 — Oyun içi canlı güncelleme (`Game.cs:297-306`):**
  - `XpModifier` ve `GoldModifier` sadece `SetDifficulty()` çağrıldığında hesaplanıyordu. Artık `_baseXpModifier * GameModsConfig.Instance.Rate.Experience` şeklinde her okumada güncel config'i alıyor.
- **Kök Neden 3 — Docker Desktop Windows bind-mount (`GameModsConfig.cs`):**
  - Linux `inotify` Windows bind-mount değişikliklerini kaçırabildiği için 1 saniyelik `LastWriteTimeUtc` polling fallback'i eklendi.

---

## 8. Altar Minimap İkonu & Ethereals / Soul Shards / Sanctified Durumu

- **Altar minimap ikonu:** `DarkAlchemyAltar.cs` içinde `MinimapActive = true` zaten açık; `ActorSno.cs`'de `p75_darkalchemy` için ayrı bir minimap icon SNO'su yok. Altar'ın hemen arkasındaki alan New Tristram'ın normal **artisan** bölgesidir (sezon artisanı değil).
- **Ethereals (S24/S32):** `p71_ethereal` `AffixGenerator.cs` ve `Item.cs`'de zaten tanımlı. Eksik: 21 Ethereal silahın `UniqueItemStats` taban hasar değerleri.
- **Soul Shards (S25/S30/S36):** `ActorSno._p72_soulshard_01..07` tanımlı. Eksik: Hellforge Ember ile rank 0–3 yükseltme ve shard pasif güçleri.
- **Sanctified (S27/S34):** `ActorSno._p74_consumable_sanctify_legendary_item = 487667` tanımlı. Eksik: Angelic Crucible kullanım handler'ı (`Item_was_sanctified`, sınıf özel sanctified gücü).

---

## 9. Adventure Mode Act 1 Çıkış/Giriş Döngüsü & Kapalı Kapı (Çözüldü)

- **Log kanıtı:** `18:36:45`: `Portal has been activated, Id: _g_portal_rectangle_orange, LevelArea: 19947, World: 71150 (trout_town)` — geri dönüş portalı `x1_tristram_adventure_mode_hub` (`332336`) yerine tekrar `trout_town` (`71150`)'a atıyordu.
- **Kök Neden 1 (`Portal.cs:1262`):** `trout_town` → `x1_tristram_adventure_mode_hub` (`StartingPointActorTag == 483`) portalı **her modda** `trout_town` (`338`) olarak üzerine yazılıyordu. Artık yalnızca campaign modda (`CurrentActEnum != ActEnum.OpenWorld`) yönlendiriyor.
- **Kök Neden 2 (`WorldGenerator.cs:566-577` ve `671-681`):** Adventure Mode'da `_trout_newtristram_gate_town` kapısı `Untargetable = true, Operatable = false, Disabled = true` ile kalıcı olarak kilitleniyordu. Artık `Door.Open()` çağrılıyor ve `Operatable = true, Disabled = false, Untargetable = false` yapılıyor.
- **Altar log kontrolü:** `hiding nearby actor` satırı loglarda çıkmadı — yani Altar'ın 18 yard çevresinde gizlenebilir bir sunucu aktörü yok; arkasındaki ağaç/yapılar istemcinin statik `trOut_Tristram_E09_S15` sahne geometrisine ait (veya daha uzak bir mesafedeyse mesafe/SNO kontrol edilir).

---

## 10. Town / Dünya Değişiminde Mana/Resource 0'lanma & RNG Debug Dropper

- **Resource reset bug'ı (`Player.cs:4607, 4629`):**
  - `BeforeChangeWorld()` ve `AfterChangeWorld()` içinde `(int)Toon.HeroTable.PrimaryResource + 1` (yanlış indeks!) kaydedilip geri yükleniyordu ve ikincil kaynak (örn. DH Discipline) hiç saklanmıyordu.
  - **Düzeltme:** `PrimaryResourceID` ve `SecondaryResourceID` ayrı ayrı kaydedilip geri yükleniyor.
- **RNG Debug Dropper:**
  - `DropCommand.cs`: `!drop [leg|ancient|primal|rare|magic|gold] [1-20]` alt komutları eklendi.
  - `rng-hotkeys.bat` + `tools/rng-hotkeys.ps1`: Numpad `1` (leg), `2` (ancient), `3` (primal), `4` (rare), `5` (magic), `6` (gold), `0` (materials) kısayolları.

---

## 11. DH Quiver + 2H Bow/Crossbow Takma & Rift Çoklu Portal (Çözüldü)

- **DH Quiver + 2H Yay/Arbalet (`Inventory.cs:1065-1122`):**
  - `Main_Hand` kontrolünde `item.Attributes[GameAttributes.Bow] > 0 || _owner.Attributes[GameAttributes.Crossbow] > 0` yerine doğrudan `Item.IsBow(type) || Item.IsHandXbow(type)` kontrolü yapıldı (artık quiver takılıyken 2H yay/arbalet sağ klikle sorunsuz takılır).
  - `Off_Hand` quiver kontrolünde bozuk `Bow/Crossbow` attribute şartı kaldırıldı; boş elde, yay/arbalet/hand crossbow ile doğrudan takılır, elde melee silah varsa envantere çıkarıp takar.
- **Rift girişinde çoklu portal (`Player.cs:2333-2398`):**
  - Giriş sahnesinde birden fazla `Portal` aktörü olduğunda hepsi kasabaya yönlendirilip açık bırakılıyordu. `entranceSetted` / `s2EntranceSetted` ile her katta yalnızca **1** dönüş portalı bırakılıp fazlalıklar `Destroy()` ediliyor.

---

## 12. Demon Hunter — Evasive Fire Sınırsız Ateş (Çözüldü)

- **Neden (`DemonHunter.cs:657-746`):** `EvasiveFire.Main()` hiçbir saldırı hızı / tick sınırı olmadan `yield break;` döndürüyordu; tuşa basılı tutulduğunda sınırsız hızda ateş ediyordu ve Discipline 0 olsa bile backflip yapıyordu.
- **Düzeltme:** `Attacks_Per_Second_Total` değerine göre tick bazlı oran sınırı (`minTicks = 60f / aps`, skill barında sahte cooldown animasyonu olmadan) ve backflip öncesi Discipline yeterlilik kontrolü eklendi.

---

## 13. Primal Minimap İkonu, Angelic Crucible (Sanctified) & Soul Shard Drop Testi

- **Primal/Ancient/Legendary minimap (`Item.cs:930-936`):** `Item.Drop(...)` artık `Item_Quality_Level >= 9 || Ancient_Rank > 0` olan her eşyada `MinimapActive = true` işaretliyor.
- **Angelic Crucible (`Item.cs:1145-1166`):** `ActorSno._p74_consumable_sanctify_legendary_item` bir Legendary/Set eşyaya uygulandığında `Ancient_Rank = 2`, `Item_was_sanctified = true` ve `Sanctified_items_unlocked = true` ayarlayıp 1 Crucible tüketiyor.
- **Test komutları & kısayollar:**
  - `!drop shard` (**Numpad 7**) — rastgele Soul Shard düşürür.
  - `!drop crucible` (**Numpad 8**) — Angelic Crucible düşürür.

---

## 14. Ethereals, Hellforge Ember (Soul Shard Rank 0–3) & 4. Kanai's Cube Slotu

- **Ethereals (`ItemGenerator.cs:232-255`):** `older == null` olan silahlar (21 Ethereal silah dahil) artık `WeaponDamageMin`, `WeaponDamageDelta`, `AttacksPerSecond` alanlarından (veya `SNOBaseItem`'dan) otomatik `UniqueItemStats` alıyor.
- **Hellforge Ember (`Item.cs:1145-1168`):** `hellforge` adlı consumable bir `p72_soulshard` üzerinde kullanıldığında `Jewel_Rank` `0 → 3` artar ve 1 Ember tüketilir.
- **4. Kanai's Cube Slotu (Sezon 22/33):**
  - `DBActiveSkills.cs`, `DBActiveSkillsMapper.cs`, `SkillSet.cs`: `LegendaryPower3` eklendi (`skills.legendarypower3`, default `-1`).
  - `KanaiCubePowers.cs`: `SeasonThemes.Current.FourthKanaisCubeSlot` aktifken `slot == 3` joker slot (Weapon / Armor / Jewelry) olarak açılıyor ve kalıcı kaydediliyor.
- **Test komutları & kısayollar:**
  - `!drop ethereal` (**Numpad 9**) — rastgele Ethereal silah.
  - `!drop ember` — Hellforge Ember.

---

## 15. Ethereals 1:1 Stat, Legendary Güç & Sınıf Pasifi Düzeltmesi

- `Item.cs:243-245`: Hardcoded `15 + InitialMonsterLevel * 1.7f` (`*14`/`*20`) ve `+1.1f APS` ezmesi kaldırıldı; artık gerçek PC 2.8.0 `WeaponDamageMin/Delta/APS` değerleri kullanılıyor.
- `KanaiCubePowers.cs`: `PickRandomWeaponPower(ToonClass)` eklendi (PC 2.8.0 `Powers` tablosundan `Slot == 0` sınıf silah güçleri).
- `AffixGenerator.cs:260-285`: Hardcoded `affixesCount = 8` kaldırıldı; her Ethereal kendi `GameBalance` affix'leri + **1 rastgele sınıf silah legendary gücü** + **1 rastgele sınıf pasifi** (`Skills.GetPassiveSkills`) alıyor.

---

## 16. Angelic Crucible Primal Reroll & Soul Shard Rank Affix

- **Angelic Crucible (`AffixGenerator.UpgradeToPrimal` + `Item.cs:1170`):** Mevcut affix snapshot'larını `affix.RemoveFrom(item)` ile temizleyip `+2` tier'da (Primal) **perfect maximum** değerlerle yeniden hesaplıyor (Chest 3, Bracer 2 soket).
- **Soul Shard rank upgrade (`Item.cs:1145-1152`):** Hellforge Ember kullanıldığında `Jewel_Rank` `0 → 3` artar ve her yeni rank için **1 ek Soul Shard affix'i** roll edilir.

---

## 17. Rift Goblin, Rift NPC & Minimap Fog

- **Goblin (`Goblin.cs`, `DeathPayload.cs:712`):** `WalkSpeed = 0` kaldırıldı (artık kaçabilir), `Hitpoints_Max` `3×` → `2×` yapıldı, Rift içinde `Goblin` kesildiğinde `Quality = Unique` yüzünden 4 adet boss/elite Rift Progress Orb düşmesi engellendi.
- **Rift içindeki tüm stray NPC'ler (`Actor.cs:863-870`):** Artık yalnızca Myriam değil, Rift içinde **Urshi** (`Artisans.Nephalem`) hariç tüm `InteractiveNPC`, `Vendor`, `Healer` ve `Ghost` aktörleri gizleniyor.
- **Harita fog notu (`Scene.cs:603-627`):** `config.mods.json`'da `ForceVisibility` zaten `false`; ancak `Scene.cs` içinde ~45 sabit sahne SNO'su (`MapRevealMessage`) doğrudan `MiniMapVisibility = true` gönderiyor.
