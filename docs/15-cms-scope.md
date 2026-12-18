# 15. 後台可編輯範圍決議

> 2026-08-28 第一次收斂（§1–§6）、2026-08-29 第二次收斂（§7）。
> 本檔是「哪些內容進 CMS、哪些回程式碼」的**單一真相來源**。
> 新增或移除任何 `Api/PageSchemas/*.json`、或在側欄加一個模組之前，先讀這份。

---

## 1. 為什麼要做這次收斂

後台當時已經做完 19 個模組、109 條 admin 端點、17 個側欄項目。問題不在做不完，在**做的比例不對**：

**唯一每天會用的功能沒做。** 表單收件匣（`ContactSubmission`）DB 表、路由、UI 全缺，三支前台表單從 2026-08-19 起一直是壞的；同時，3 筆分類、3 筆系列、5 筆認證、7 個部位各自佔著一個完整的 CRUD 畫面與側欄位置。

**六個有 CMS 區段的頁面，只有首頁真的有內容。** 打正式站核對的結果：

| 頁面 | 線上實際渲染 |
|---|---|
| `/en/about` | eyebrow + h1，story / milestones / values / manufacturing / certificates 六段全 `null` |
| `/en/resources` | 完全空白 |
| `/en/partnership` | 只有「Partnership」一個字 |
| `/en/privacy` | 完全空白 |
| `/en/products` | 只有 API 來的產品，hero 與頁尾 CTA 皆空 |

而 STATUS.md 把這 18 頁全記成「✅ 已切版可運作」—— 切版是對的，內容從來沒人填過。

**留在 CMS 的版面文案會走鐘，而且已經走過兩次。** `home.heroIntro` 被填成舊站的 hero（`cfbfb80` 修掉）；`home.whyPartner` 被填成 Company Profile PDF 的核心價值，而不是 mockup4 的 `A team your business can truly count on`。兩次都不是誰的疏忽 —— 一個開著的欄位就是一個會被填的欄位。

順帶查到兩個既存的正式站 bug，都由這次改動一併修掉：

1. **`home.featuredProducts` 存不進去。** DataJson 裡留著 `allLink`，schema 早已移除該欄位，而 25 支 schema 全是 `additionalProperties:false` —— 編輯者一按儲存就 400，錯誤還指向畫面上看不到的欄位。
2. **英文首頁的 CTA 連到中文頁。** `bodyPartBand.cta.url` 與 `promo.link.url` 在 EN 都是 `/zh-TW/…`：URL 標了 `x-localeInvariant` 被當成跨語系共用欄位，中文內容匯入一跑就把英文版蓋掉。

---

## 2. 判準

**問題不是「這是頁面還是實體」，而是「這個欄位改了會不會撞壞版型」。**

### 進 CMS
- **圖片**（media）—— preset 已鎖住比例，換圖不會壞版；而換形象照是很自然的維護動作
- **引用清單**（`ref:Download` / `ref:Article` / `ref:Certification`）—— 策展行為：這次要露出哪幾份
- **會隨檔期／時間變的文案** —— 首頁輪播、客戶見證、里程碑年份、法務條文

### 回程式碼
- **區段標題**（`Hero products`、`Latest news`、`Recently published`）
- **版面標籤與 `allLink`**（`All news →`、`All downloads →`）
- **固定 CTA 的按鈕文字**（`Contact us`、`Submit inquiry`）
- **品牌宣言**（核心價值、合作優勢）—— 改它等於改品牌，不是改內容
- **等同導覽的東西**（Resources 的四大入口卡就是次導覽的四個去處，而次導覽本來就明訂不可編輯，見 [09](09-page-blocks.md) §0.2）

### 連結一律不進 CMS
就算區段留下來，**URL 也在渲染時就地組 `/${locale}/…`**。這是上面第 2 個 bug 的根治方式：`x-localeInvariant` 用在 URL 上是設計錯誤，本次以「連結不存進 CMS」規避，沒有修 `SyncInvariant` 本身。

---

## 3. 逐支裁決（25 → 19）

### A. 整支刪除（6 支）—— 純版面文案，無 media 無 ref
`home.whyPartner`、`home.latestNews`、`about.values`、`resources.hero`、`resources.hubCards`、`resources.ctaPanels`

### B. 只留圖片欄位（6 支）
| schema | 留 | 移出 |
|---|---|---|
| `about.hero` / `partnership.hero` / `products.hero` / `privacy.hero` | `band` | eyebrow / title / lead |
| `home.bodyPartBand` | `background` | title / lead / cta / 四個 tiles |
| `products.cta` | `background` | title / body / 兩顆按鈕 |

### C. 保留但刪掉標籤欄位（7 支）
| schema | 留 | 移出 |
|---|---|---|
| `home.featuredProducts` | `promo` | `title` |
| `about.milestones` | `background`, `items` | `title` |
| `about.manufacturing` | 兩張圖, `points` | `title` |
| `about.certificates` | `items` | `title`, `lead`, `cta` |
| `resources.quickDownloads` | `items` | `title`, `allLink` |
| `resources.recentlyPublished` | `mode`, `items` | `title`, `allLink` |
| `partnership.becomePartner` | 其餘 | `submitLabel` |

### D. 完全不動（6 支）
`home.heroSlider`、`home.testimonial`、`about.story`、`partnership.oemOdm`、`partnership.distributor`、`privacy.content`

> `about.story` 保留了它的 `title`，與 C 類的判準不一致。理由是它與 RTE 內文是同一段文字，
> 編輯者改故事時本來就會一起改標題。這是個刻意的例外，不是漏掉的。

### 正式放棄
[09](09-page-blocks.md) 規格上未實作的 **12 頁 / 約 32 個區段**（`labels`、`cta`、`hero` 之類）。
那 12 頁的前台文案早已寫死並上線運作，改記為定案而非欠債。

---

## 4. 連帶的技術決定

### 4.1 在讀取邊界修剪，寫入端維持嚴格
`SectionWalker.PruneUnknown` 在 `PageHandler.AdminGetAsync` 與 `GetPublicAsync` 兩處把 schema 已不存在的欄位剪掉。

- **為什麼要剪**：同步器只比對檔名，看不到欄位；DB 裡的 DataJson 不會跟著 schema 收斂。後台把整包舊資料載進表單、`SchemaForm` 的 `onChange({ ...value })` 原封送回、撞上 `additionalProperties:false` → 400。
- **為什麼不在寫入時剪**：那會把「多餘欄位 → 400」從防呆變成靜默丟棄。
- **為什麼公開端點要剪在 `IsRenderable` 之前**：沒有 `required` 的 schema 會走 `data.Count > 0` 這條 fallback，只剩髒欄位的區段會被誤判成有內容。
- 遞迴方向與 `WalkCore` **相反**（以 data 為主）—— schema 驅動的走訪永遠看不到「schema 裡沒有」的鍵。

### 4.2 `required` 要跟著 properties 收縮
`required` 不會自動跟著走。留一個 properties 裡沒有、又被 `additionalProperties` 禁止的名字，那支區段會**永遠存不進去**。

只剩圖片的區段一律拿掉 `required`：`IsRenderable` 退回 `data.Count > 0`，沒放圖就不回傳，而 `PageBand` 本來就 `if (!image) return null`，視覺結果相同。

### 4.3 gate 從「區段物件」改成「真正的內容」
收斂後 `about.certificates`、`resources.quickDownloads` 的欄位**全部是 `x-localeInvariant`**，缺該語系翻譯列時 `GetPublicAsync` 會整段不回。所以前台一律寫成：

```tsx
{certItems.length > 0 && …}     // 而不是 {certificates && …}
```

### 4.4 側欄依「多久會動一次」分三群
判準與既有的角色規則同源：改動會不會波及全站 URL 或屬系統管理。

```
日常     表單收件匣 · 產品 · 文章 · 頁面內容
內容     應用方案 · FAQ · 下載 · 銷售據點 · 媒體庫
進階 ▸   分類與子分類 · 系列 · 認證 · 導覽選單 · 轉址 · 設定 · 使用者
```

「進階」預設摺疊。

> ⚠️ **這一段已被 §7 取代**（2026-08-29）：17 項降為 9 項，「進階」整群消失。
> 保留原文是為了讓下面那節的「為什麼又改一次」讀得懂。

---

## 5. 已知殘留

- ~~**`SyncInvariant` 走不進陣列**~~：2026-11-13 修掉。當時判斷「這條路徑沒有使用者」是錯的，輪播圖、里程碑年份、合作類型 key 都走這條，見 [09](09-page-blocks.md) §9.3。
- **頁面內容的完整度儀表語意變弱**：`sectionLevels` 的判準之一是 `已填欄位數 >= required.length + 1`，`required` 變短之後會更容易滿分。要精準需改成逐 schema 計算，本次不動（會在同一個 PR 裡混進第二件事）。
- **`x-localeInvariant` 用在 URL 上是設計錯誤**，本次以「連結不進 CMS」規避而非修復。
  ⚠️ 漏了一格：`home.featuredProducts.promo.link.url` 還在 schema 裡，英文首頁的型錄卡因此一直連到
  `/zh-TW/products`（2026-11-13 稽核實測）。改由前台 `localizeHref()` 在渲染時校正語系前綴。

## 6. 這次沒有做的

- **reCAPTCHA**：v3 已接（2026-08-31）。**低分不擋件**，只把該筆狀態記成 `spam` 並跳過通知信 —— 收件匣既有的狀態篩選就是複核介面，詳情頁多一列分數說明「為什麼被標成垃圾」。金鑰未設定時整段跳過，表單照常運作。
- **媒體 reprocess**：低頻操作，需要時走 `.http`。
- **標籤管理畫面**：API 保留，文章編輯裡照樣能掛標籤。
- **部位新增／刪除**：7 筆固定，只能改名與排序。


---

## 7. 第二次收斂（2026-08-29）：側欄 16 → 9

### 7.1 這次的判準不是「多久動一次」，是「在哪裡改」

§4.4 把側欄依編輯頻率分群，那解決了「今天要做什麼」的問題，
但沒解決另一個：**同一件事被拆在兩個畫面**。

最刺眼的是認證。編輯者在「頁面內容 → 關於我們 → 05 認證」看到的是一個下拉選單，
選的是 slug；標章文字、說明與標章圖要跑到「進階 → 認證」改，改完再走回來。
資料庫上這是兩張表沒錯，但對編輯者而言那是同一件事：**「把關於我們那一段的認證弄好」**。

新的判準：**一個單元的內容，在它露出的地方維護。**

```
日常   表單收件匣 · 產品 · 文章 · 頁面內容
內容   應用方案 · FAQ · 下載 · 銷售據點
帳號   使用者
```

九項，沒有摺疊群組。

### 7.2 逐項裁決

| 原側欄項 | 去向 | 理由 |
|---|---|---|
| 認證 | → 頁面內容 → 關於我們 → 05 認證，就地編輯 | 它只在那一頁與產品頁露出，沒有獨立存在的理由 |
| 分類與子分類 | → 產品畫面的分頁 | 是產品的屬性，不是另一個模組 |
| 系列 | → 產品畫面的分頁 | 同上 |
| 媒體庫 | → 刪除，改成每個欄位就地上傳 | 見 §7.3 |
| 導覽選單 | → 刪除，寫進 `SiteHeader` / `SiteFooter` | 見 §7.4 |
| 轉址 | → 刪除，改成 slug 變動時自動建規則 | 見 §7.5 |
| 設定 | → 刪除，寫進 `apps/web/lib/company.ts` | 見 §7.4 |

「認證就地編輯」由 `SchemaForm` 的 `case 'ref'` 依 `x-refEntity` 分流
（`CertificationRefField`），**不是**在 `PageEdit` 開一個 about 專用分支 ——
逐頁自訂面板一旦開了頭，schema 驅動就不再成立。

⚠️ 認證是**共用的**：同一筆同時餵 About 的認證帶與產品頁的標章列。
就地編輯反而更容易讓人以為只影響這一頁，所以區段頂端固定印一行共用關係的提示。

> `resources.quickDownloads`（ref:Download）與 `resources.recentlyPublished`（ref:Article）
> 維持下拉。那兩者的擁有者本來就是側欄上的一級項目，不像認證是藏在「進階」裡的孤兒。

### 7.3 媒體庫：上傳回到欄位

**改之前**：`ImageField` / `ImageList` / `FileField` 一律開一個對話框列出既有 blob，
圖不在庫裡時它直接叫編輯者離開（「請先到媒體庫上傳」）。全站唯一的
`<input type="file">` 在媒體庫那一頁。填一個欄位要離開表單再走回來。

這**本來就偏離 [03](03-cms.md) §6** —— 那裡寫的流程一直是欄位層級的
（「上傳格顯示該欄位 preset 的建議尺寸 → 選檔 → `POST /admin/media`」）。

**改之後**：每個欄位一顆「選擇圖片」開系統選檔視窗，選完就地預覽並套用。
**檔案在按下儲存時才真的上傳**（2026-09-16）—— 沒有媒體庫可以清孤兒圖，
就不能讓「點開看看」在雲端留下東西。見 [03](03-cms.md) §6。
`components/MediaField.tsx` 的三個元件 props 不變，13 個呼叫點一行沒改
（`UploadResult extends MediaItem`）。

**每個上傳欄位下方一律顯示尺寸與比例提示**（[11](11-media-specs.md) §1.1 的硬性要求）。
整句由後端 `MediaPreset.Hint(locale)` 產生，前端只放 `<PresetHint presetKey>` ——
所以新增欄位只要指定 `presetKey`，提示自動出現。以前這句話藏在對話框標頭裡，
對話框一拆就必須落回欄位。

**刻意放棄的兩件事**：

- **引用反查**：`MediaUsage` 仍由 `MediaUsageWriter` 在每次存檔時重建（伺服器端照常運作），
  只是沒有 UI 讀它。
- **刪除媒體**：孤兒圖會留在 Blob。儲存成本可忽略，而 409 引用保護本來就在伺服器端。

alt 文字沒有放棄 —— 它移到欄位裡（縮圖旁的輸入格，離開焦點時 `PATCH /admin/media/{id}`）。
全站的 `<img alt>` 都取自 `Media.AltText`，那是不能一起丟掉的。

### 7.4 導覽與設定：本來就沒在用

`MenuItem`、`Setting`、`Redirect` 三張表**從來沒有 seed，線上是空的**。
`SiteHeader` / `SiteFooter` 一直在跑自己的 `FALLBACK` 常數，Contact 頁一直在跑
自己的預設值 —— 所以「可以在後台改」是個沒兌現的承諾，還讓同一份地址散在兩處。

- 導覽 → `SiteHeader` / `SiteFooter` 的 `NAV` 常數。這與 §2「等同導覽的東西回程式碼」
  是同一條判準：主選單本來就該和 Resources 次導覽一樣寫死。
- 公司資訊 → `apps/web/lib/company.ts`（地址／電話／信箱／營業時間／LinkedIn）。
- `seo.defaultTitle` / `seo.defaultDescription` 兩個鍵**從來沒有消費者**（`layout.tsx` 寫死），
  直接消失。

**順手修好的線上缺漏**：頁尾的 LinkedIn 連結原本靠 `social.linkedin`，
沒有 fallback，所以線上頁尾根本沒有那一條（mockup4 有）。現在是常數，連結回來了。
⚠️ 網址目前是推定值，待品牌方確認。

`GET /menus`、`GET /settings` 與兩組 admin 端點一併移除；
`MenuItem` / `Setting` 的**資料表與實體保留**（刪表要走「擴張→遷移→收縮」三支 PR，收益為零）。

連帶：`layout.tsx` 是 `force-dynamic`，每個請求都會跑 —— 現在每頁少兩次 API 往返。

### 7.5 轉址：從「一個畫面」變成「一個副作用」

轉址不是一種內容。沒有編輯者會為了樂趣去新增一條規則，他們只會改 slug，
然後在幾個月後才發現舊連結壞了。

`Api/Services/RedirectWriter.cs` 在下列改動發生時自動寫 301：

| 改動 | 影響的網址 |
|---|---|
| 產品 slug／分類／子分類 | 該產品的四段網址 |
| 文章 slug／type | `/news/{slug}` ↔ `/insights/{slug}` |
| 分類 slug | 分類落地頁 ＋ 其下所有子分類頁 ＋ 其下所有產品 |
| 子分類 slug 或換分類 | 子分類落地頁 ＋ 其下所有產品 |

⚠️ **`Redirect.FromPath` 存的是含語系前綴的完整路徑**（middleware 先轉址、再補語系前綴），
所以每次改動都要**逐語系各寫一條**。

`FromPath` 有唯一索引，所以既有規則是**更新**而不是插入：A→B 之後再改成 C，
結果是 A→C。同時把任何指向舊路徑的規則一起改指新路徑，避免 A→B→C 兩段跳轉。

**兩個原本擋著的操作因此解禁**（它們的註解都寫著「轉址要人工判斷」）：

- 已發布的文章不能改 `type`
- 底下還有產品的子分類不能換分類

舊站那份一次性對照（[10](10-legacy-content.md) §10）仍走 `Api/http/phase7-site.http`，
admin 的轉址端點為此保留，只是沒有 UI。

### 7.6 已知殘留

- **preset 漂移**：[11](11-media-specs.md) §5.2 說 `Article.CoverMediaId` → `wide-16x9`、
  News 圖庫 → `photo-4x3`，程式碼兩處都是 `content-16x9`。
  舊流程下這只是「篩選看不到某些圖」；**改成就地上傳之後，欄位宣告的 preset
  直接決定實際縮圖尺寸**，所以這條漂移從此是實質的。既有內容是照程式碼的 preset 傳的，
  貿然改反而對不上，本次維持現值待拍板。
- `Download.productIds` 在後台是唯讀顯示，全站沒有地方能編輯這個關聯。
- `RefField` 的 Article 選項固定 `pageSize: 100` 且無搜尋，超過 100 篇會靜默截斷。
- [09](09-page-blocks.md) §429 規劃過以 `settingKey` 取值的 `infoPanel` 區塊 ——
  全 repo 零實作，隨 §7.4 一併記為放棄。

---

## 8. 第三次收斂（2026-08-30）：拿掉稽核紀錄

`AuditLog` 連同 `AuditLogInterceptor` 整組移除，migration `DropAuditLog` 把表刪掉。

**理由**：這是一個內容量固定的形象網站 —— 18 頁版面、149 支產品、四個角色、
編輯者大概不到十個人。稽核紀錄卻是**每一次寫入都長一列，而且沒有任何人會去看**：
沒有 API 端點讀它，後台沒有畫面，也沒有保留期限或清除機制。
一次產品匯入就是上百列，`DataJson` 還把整筆實體的欄位值都存了一份。
它會變成 DB 裡最大的一張表，而它的用途在這個規模上是零。

稽核紀錄要成立，前提是「有人會因為它去追一件事」—— 那需要查詢介面、保留策略、
以及夠多的編輯者讓「誰改的」真的成為問題。三個前提本案都不成立。

**替代**：誰最後改的仍留在 `Product` / `PageSection` 的 `UpdatedBy` / `UpdatedAt`。
真要回溯內容，走 Azure SQL 的備份還原（[07](07-azure-deployment.md)）。

**沒有連帶影響**：`AuditLog` 從來沒有對外的端點，[api-routes.md](api-routes.md) 裡也沒有它，
後台沒有任何畫面讀它。移除只動到 API 內部。

`Services/CurrentUser.cs` **留著** —— 它是「目前操作者」的正解（`IHttpContextAccessor`
在 Functions worker 不會被填充，見 [13](13-api-roadmap.md) 踩坑 2026-08-17），
`AppRouter` 仍在驗證後設定它，之後任何需要操作者的服務都該走它，不要再繞回去。

⚠️ 這是一支**破壞性 migration**（`DROP TABLE`）。目前尚未有正式站，所以直接刪；
若正式庫已有想留的紀錄，套用前先備份 —— 遷移是在 Function App 啟動時自動套用的，沒有攔截點。

---

## 9. 收尾（2026-08-30）：把「不能編輯」變成看不見

§3 把 12 頁的版面文案判回程式碼，但後台當時只是**照列不誤**：
`GET /admin/pages` 回全部 18 列，`routes/Pages.tsx` 對 `sectionCount === 0` 印一顆
「尚未開放編輯」的徽章，tooltip 寫「這一頁的 schema 檔尚未撰寫」。

那句話把**定案**寫成了**待辦**。編輯者（與客戶）唯一合理的反應是每隔一陣子問一次
「那些什麼時候開放」。決議本身沒問題，出口沒收乾淨而已。

### 9.1 6 頁的頁頂 band 其實從來沒上線

收尾時先查到一個真的缺口。mockup4 有 10 頁在頁首放同一條 16:3 的 band，
但 `PageBand` 的圖來源是 CMS 的 `hero.band`，而其中 6 頁
（Applications／FAQ／Insights／News／Downloads／Where to Buy）連 schema 都沒有 ——
**那 6 頁根本沒有渲染 band**，線上是 h1 直接接在頁首下面。

`pnpm --filter web mockup:check` 一直是 100%，因為
[`tools/mockup-diff/page-map.json`](../tools/mockup-diff/page-map.json) 把
`PageBand.tsx` 列進了那 6 頁的檔案清單 —— 檔案在清單裡，宣告就算覆蓋到，
但頁面實際上沒有 import 它。**宣告集合比對證明不了某個元素有被渲染**，
這是這個工具的結構性盲點，不是設定寫錯。

**修法**：band 跟著版面文案一起寫死。三張品牌圖樣進
`apps/web/public/brand/bands/`，由 [`apps/web/lib/bands.ts`](../apps/web/lib/bands.ts)
的 `BRAND_BANDS` 以 `MediaRef` 的形狀提供，所以 `PageBand` 一行都不用改 ——
它不需要知道圖是後台上傳的還是常數。

- 圖樣取自 mockup4 的 A4 母檔（2480×3508）**置中裁 16:3**。mockup4 是拿 1200 寬的
  直式圖交給 `object-fit:cover` 現場裁，可視範圍相同、解析度更高。
- webp 階梯照 `page-band` preset（2560/1600/1200/800），**只縮不放**所以上限是
  裁切後的實際寬度 2480 —— 與 API 產變體的規則一致（[11](11-media-specs.md) §2a）。
- 全部 15 個檔共 288KB。是平塗向量圖樣，webp 每張 1–22KB。

> **about／products／partnership／privacy 的 band 維持後台可換圖**（§3B 的裁決不動）。
> 代價是後台會出現「有些頁能換頁頂圖、有些不能」的不一致，需要在交接時講一句。
> 那四頁的 band 是形象照的版位，這 6 頁的是品牌圖樣，本來就是兩種東西。

> ⚠️ **【2026-09-17 推翻，見 §10】** 上面這段的「維持寫死」已不成立：
> 10 頁的 band 一律由 CMS 供給，`BRAND_BANDS` 降為沒換圖時的預設值。
> 本節其餘內容（圖樣來源、裁切與階梯）不變。

### 9.2 清單濾掉沒有區段的頁

`AdminListAsync` 加 `.Where(p => p.Sections.Any(s => s.IsEnabled))`，18 列變 6 列，
`Pages.tsx` 的徽章分支隨之刪除。

判準是**「有沒有啟用中的區段」而不是寫死的名單** —— 哪天補了 schema 檔，
同步器建完列就會自己回到清單上，不必記得回來改這裡。

清單底下留一句 `form-hint`：

> 只列出有內容可以改的頁面。FAQ、下載、銷售據點、應用方案、文章這些頁面的
> 版面文字與頁頂圖固定不變，實際內容在左側各自的項目裡維護。

用側欄上的原字指路。少了 12 列本身不會讓人困惑，**找不到「最新消息」才會** ——
所以這句話要回答的是「我要改的東西在哪」，不是「為什麼少了 12 頁」。

---

## 10. 2026-09-17：那 6 頁的頁頂圖改回後台可換（客戶要求）

§9.1 把 Applications／FAQ／Insights／News／Downloads／Where to Buy 的 band
跟著版面文案一起寫死。**這一項推翻**：10 頁的 band 一律由 CMS 的 `hero.band` 供給。

推翻的理由就是 §9.1 自己留下的那句代價 ——「後台會出現有些頁能換頁頂圖、有些不能的
不一致，需要在交接時講一句」。實際交接時那句話講不通：**站在後台看，那十條 band
長得一模一樣**，「這四頁的是形象照版位、那六頁的是品牌圖樣」是我們的分類，不是
編輯者的。頁頂圖是換起來最沒有風險的東西（preset 鎖住 16:3，換圖撞不壞版型），
用 §2 的判準它本來就該進 CMS，§9.1 是被「這 6 頁沒有 schema 檔」的實作現況帶著走。

### 10.1 做法

- 補 6 支 `{pageKey}.hero.json`，內容與 `privacy.hero.json` 逐字相同（只有一個
  `band`，`x-mediaPreset: page-band`、`x-localeInvariant`）。**沒有 migration** ——
  `PageSection` 列由啟動時的同步器依 schema 目錄建立（本機實測：`新增 6、停用 0`）。
- `BRAND_BANDS` 從「寫死的圖」變成**預設圖**：`lib/bands.ts` 的 `pageBand(page, fallback)`
  取得出 `url` 就用編輯者的，否則退回原本那三張品牌圖樣。
  **這 6 頁沒有人會特地去設一張圖**，預設圖直接是對的那一張，不是一條空白。
- 那三張品牌圖樣**留在 `public/brand/bands/`**，不改成上傳一次進 Blob ——
  預設值進資料庫就會變成「可以被刪掉的預設值」。
- 退回預設的條件是**解析得出 `url`**，不是「欄位有值」。媒體被刪掉的引用由
  `SectionWalker.ResolveMedia` 整個移除（安全），但值若不是合法 uuid，後端不認得那是
  媒體欄位，會**原字串回傳** —— 直接往下傳會渲染出 `src={undefined}` 的破圖。

### 10.2 連帶

- `GET /admin/pages` 由 6 列變 **12 列**（判準沒改，仍是「有沒有啟用中的區段」）。
  濾掉的剩 6 頁：Contact 與四支共用版型。
- 清單底下那句 `form-hint` 改寫 —— 原句說這幾頁「版面文字與頁頂圖固定不變」，
  現在頁頂圖能改了。新的困惑點也換了位置：**這幾頁點進去只有一張圖**，
  條目本身在側欄各自的項目裡，這才是要講的那句。
- `Api/PageSchemas/` 19 支 → **25 支**，pageKey 6 → **12**。

---

## 11. 2026-10-12：套用客戶的英文文案定稿

來源：`EuniceMed_官網英文文案_最終版（中文說明）.docx`（含 SEO／GEO 建議）。
逐條放哪裡沿用 §2 的判準，**沒有新增或移除任何 schema**。

| 文案 | 去處 |
|---|---|
| Title、Meta、H1、hero、區段標題、引言、卡片、按鈕 | 各頁 `COPY`（中文由我方依英文定稿新譯） |
| 型錄橫幅、見證標題、里程碑、製造要點、經銷／OEM／成為夥伴 | 既有 CMS 區段 |
| 分類名稱與說明、部位 MapCopy、特殊照護 Lead、FDA 認證、產品名 Title Case | DB 實體 |
| OEM/ODM FAQ | DB `Faq`，**新分類 `oem`**（Partnership 頁讀這個分類） |

推送腳本：`tools/migration/copy-final-2026-10.py`（預設預覽，`--apply` 才寫入）。

### 11.1 連帶的技術決定

- **SEO title 與 H1 分開**：定稿的 title 是完整字串（`… | EuniceMed`），
  `pageMetadata()` 加了 `absoluteTitle`，不再套 layout 的 `%s · EuniceMed` 樣板。
  七個主要頁面的 `COPY` 都多了 `meta: { title, description }`。
- **首頁與 Resources 的 H1 在眉標那一行**，品牌句大標改成 `<p>`、樣式不變。
- **頁級 JSON-LD**：首頁 `WebSite`、About `AboutPage`、Products／Resources `CollectionPage`、
  Applications／Partnership `WebPage`（後者另加 `FAQPage`）。Organization 補 `foundingDate`。
- **合作類型 enum 擴充** `private-label`、`bulk`：schema 是 API 的嵌入資源，**要先部署 API** 才存得進去。
- **首頁商品卡眉標改顯示子分類名稱**（原為系列）；顏色仍依系列，保留支撐強度的色碼。
- **產品圖 alt 在前端組句**（`lib/alt.ts`），不再用 `Media.AltText` ——
  那個欄位不分語系，中文頁會拿到英文 alt。
- **FDA 認證建成草稿**：認證一發布就出現在**每個**產品頁的標章列，
  而 FDA 登錄的涵蓋範圍未確認。確認後在後台發布即可，About 已掛好引用。
- FAQ 的折疊列抽成 `components/FaqList.tsx`，FAQ 頁與 Partnership 共用。

### 11.2 黃底待確認項：沒有上線

見證引言、成功高中贊助、創辦人故事、ISO/CE 取得年份、LYCRA®（先用替代寫法 premium elastic yarn）、
證號／機構／效期與 FDA 範圍、hyperextension braces（先拿掉）、MOQ 與交期（FAQ 兩題為草稿）、
回覆天數（兩頁仍各寫 1 天與 2 天）、藥局／網店／海外代理名稱、ISO & CE 證書 PDF。
處理原則：線上已有內容的維持現狀，沒有的就不顯示。

> 證號／機構／效期**不能放進 `CertificationTranslation.SubLabel`** ——
> 那一欄已存著「Quality management」這類短標，產品頁在用。資料到手時要另開欄位。

## 12. 2026-10-20：套用客戶的中文文案定稿

來源：`EuniceMed_官網中文文案_中英對照.docx`（依英文定稿逐格撰寫，含中文 SEO 關鍵字配置）。
§11 的中文是我方新譯，這次全面換成客戶版。去處與 §11 相同，**沒有新增或移除任何 schema**：
版面文案改各頁 `COPY` 的 `zh-TW`，CMS/DB 那一半由 `tools/migration/copy-zh-2026-10.py` 推送（只動 zh-TW）。

### 12.1 與定稿不同的地方

| 定稿 | 實作 | 理由 |
|---|---|---|
| 中文站網址 `/tw/…` | 維持 `/zh-TW/…` | 語系前綴是全站路由、hreflang 與 sitemap 的基礎；改它是另一件事 |
| 母公司「康譜企業」、版權「康譜企業有限公司」 | 照定稿 | 取代先前用的「康得適」。隱私權聲明與文章內文裡的舊名由腳本的 `run_rename` 一併換掉 |
| 分類名稱 | 取篩選標籤那組：醫療彈性襪／骨科護具／足部照護 | 分類名同時是卡片標題與篩選標籤，只能有一個值（定稿待確認第 4 項） |
| About 品牌故事第 1 段的創辦人故事 | 不放 | 黃底待確認，英文站也還沒上 |
| 成功高中消息標題的「EuniceMed 康譜贊助的」 | 拿掉 | 贊助關係待確認，英文標題也沒提 |
| 製造要點的 LYCRA® | 用「高品質彈性纖維」 | 與英文站的替代寫法一致，確認後兩邊一起改 |
| 回覆天數、MOQ／交期數字 | 維持線上現值／草稿 | 定稿留白 |
| 產品中文名（英文型號＋中文品名） | **未做** | 文件只列 11 個例子；品名要以「產品資料表（客戶回覆）」整批套 |

---

## 11. 2026-10-25：沒傳圖的 banner 一律隱藏（客戶要求）

§10.1 讓那 6 頁在沒換圖時退回 `BRAND_BANDS` 的品牌圖樣。**這一項推翻**：
前台所有 banner，後台沒傳圖就整段不渲染。

- `lib/bands.ts` 的 `pageBand(page)` 不再收 fallback，取不出 `url` 就回 `null`，
  `PageBand` 收到 `null` 本來就不渲染。10 頁一律走這支（about／products／partnership／privacy
  原本直接傳 `hero?.band`，順便收進來 —— 那樣碰到非 uuid 字串會渲染破圖，見 §10.1 最後一點）。
- `BRAND_BANDS` 與 `public/brand/bands/` 三張圖樣移除。要用那三張，從 git 歷史
  （或 mockup4 的 A4 母檔）取出後在後台上傳。
- 分類／子分類的 `CategoryHero`：沒有 `heroImage` 就不渲染右側 16:10 圖框，
  文字改為單欄（`max-width:760px`，與 `PageHero` 同寬）。
- 首頁 `HeroSlider` 早已是「沒有任何一張有圖就整段 `null`」，不動。
- 首頁的 `bodyPartBand` 背景與 products 的 `cta` 背景**不算 banner**——
  那兩段承載內容（人體圖、CTA），沒圖時維持純色底而不是隱藏整段。


---

## 13. 2026-10-30：中文文案定稿 1030 版

來源：`EuniceMed_官網中文文案_1030.docx`（依中英對照 v1.1，取代 §12 的 10-20 版）。
去處與 §12 相同，**沒有新增或移除任何 schema**：版面文案改各頁 `COPY` 的 `zh-TW`，
CMS/DB 那一半直接改 `tools/migration/copy-zh-2026-10.py` 的定稿值後重跑（冪等，只動 zh-TW）。
不另開一支腳本 —— 兩支腳本各寫各的版本，重跑順序一錯就互相蓋掉。

整份的用詞統一：代理商 → **經銷商**、長輩 → **長者**、拇指外翻 → **拇趾外翻**（應用方案說明保留「俗稱拇指外翻」）。

### 13.1 與定稿不同的地方

§12.1 的 `/tw/` 網址、LYCRA®、回覆天數與 MOQ／交期數字、產品中文名照舊，以下是這次新增或變動的：

| 定稿 | 實作 | 理由 |
|---|---|---|
| 頁尾標語 `Not Just a Motion` | 維持 `Support feels personal` | 2026-10-27 起品牌主張已換（CLAUDE.md §1），定稿這格是沿用舊版；**2026-10-30 確認用 Support feels personal** |
| About 第 1 段的創辦人 Jeffery Lan 故事 | 不放，從「立志幫助更多人……」接起 | 使用授權仍在待確認清單 |
| 成功高中標題的「EuniceMed 贊助的」 | 拿掉 | 同 §12.1，贊助關係仍待確認 |
| 分類名稱 `足部照護與鞋墊` | 照定稿 | 1030 版卡片標題與篩選標籤已一致；資料表寫「足部照護」，待確認清單第 9 項拍板後再改 |
| 應用方案選配第 4 張「循環照護」 | **未做** | 沒有對應的 `Application`，要新增一列（含英文與產品掛載），另案 |
| 熱門下載的檔名列（`2025 完整產品型錄・英文版・PDF・11.2 MB`） | 不動 | 由 `Download` 資料組出，語言與大小是欄位，不是文案 |
| 旗艦店名稱 `康譜旗艦店` | 照定稿 | 正式中文名稱仍待確認（定稿暫寫） |

---

## 14. 2026-11-17：首頁／About／Products 的版面文案開回後台（客戶要求）

客戶在後台找不到首頁 H1 與引言、About 與 Products 頁首等處的編輯位置。這些字是
§2「區段標題、版面標籤、品牌宣言回程式碼」那條判準移出去的。**這一項對這三頁推翻**；
其餘 9 頁（Partnership、Resources、FAQ…）維持 §2 不動。

### 14.1 做法：CMS 覆寫，`COPY` 當預設值

不是把文案搬進 DB，而是**疊一層**：各頁的 `resolveCopy(locale, page)` 逐欄
`copyText(後台值, COPY 定稿)`（`apps/web/lib/page.ts`），有填用後台、空白或沒有那一列就用定稿。

- **上線當下畫面一個字都不變**：後台全空也照樣渲染定稿，不需要搬資料才能部署。
- **語言純度不受影響**：退回的預設值本身就是該語系的。
- **清空＝還原**：編輯者把欄位清空就回到定稿，不會出現一行空白。
- 固定數量的清單（四個部位格子、合作優勢四欄、核心價值三張）以 `copyItems()` **依位置**覆寫，
  數量以預設值為準 —— 版型就是那幾欄。圖示與連結不開放。
- **連結仍不進 CMS**（§2 不變），只開按鈕文字。
- 停用區段（`_enabled: false`）視同沒填，回到預設值。

| 頁 | 區段 | 開放的欄位 |
|---|---|---|
| Home | `intro`（新） | 眉標（H1）、大標（`**…**` 標品牌青）、引言 |
| | `featuredProducts` | 區段標題、副標、引言 |
| | `bodyPartBand` | 標題兩行、引言、按鈕文字、四個格子的名稱與說明 |
| | `partner`（新） | 標題、引言、四個優勢、按鈕文字 |
| | `news`（新） | 標題、「全部消息」「閱讀全文」文字 |
| | `seo`（新） | SEO title／description |
| About | `hero` | 眉標、H1 兩行、引言 |
| | `milestones`／`manufacturing`／`certificates` | 區段標題（＋引言、按鈕文字） |
| | `coreValues`（新） | 標題、強調字、引言、三項承諾 |
| | `seo`（新） | SEO title／description |
| Products | `hero` | 眉標、H1、引言 |
| | `cta` | 標題、內文、兩顆按鈕文字 |
| | `seo`（新） | SEO title／description |

不開放：Products 的篩選列標籤與筆數、產品內頁與分類頁的固定標籤（「產品特色」「規格與尺寸」…）——
那些是介面字，不是文案。產品、分類本身的內容本來就在「產品」裡改。

`Api/PageSchemas/` 25 支 → **32 支**（新增 7 支）；pageKey 數不變。

### 14.2 ⚠️ 欄位名刻意不用 `title`／`lead`／`eyebrow`

**新區段不沿用舊區段名，既有區段的新欄位也不沿用舊欄位名**，否則舊內容會復活：

- **區段**：`home.heroIntro`／`whyPartner`／`latestNews`、`about.values` 的列還停用著留在 DB
  （§3A，同步器永不硬刪）。同名的 schema 一放回來，同步器會**重新啟用並帶回原內容** ——
  而其中兩支正是 §1 說的填錯過的那兩支。所以新區段叫 `intro`／`partner`／`news`／`coreValues`。
- **欄位**：§3B／§3C 拿掉欄位時，DB 的 DataJson 沒有跟著改，只是讀取時被 `PruneUnknown` 剪掉（§4.1）。
  欄位名一回到 schema，剪裁就不再生效。本機實測 `home.bodyPartBand` 的英文列還留著 mockup4 時期的
  `title`／`lead`／`tiles`，**格子順序還是「腰背、膝部、足踝」**，照位置覆寫會把 Back & Waist 掛到膝蓋圖示上。

因此文字欄位一律改用從未出現在 git 歷史裡的名稱：

| 意思 | 欄位名 |
|---|---|
| 眉標 | `kicker` |
| 標題／第二行 | `heading`／`headingLine2` |
| 副標 | `subheading` |
| 引言 | `intro` |
| 內文 | `bodyText` |
| 部位格子 | `tileCopy` |
| 按鈕文字 | `ctaLabel`／`primaryLabel`／`secondaryLabel`／`allLabel`／`readLabel` |

編輯者看不到欄位名 —— 後台標籤取自 schema 的逐欄位 `title`（2026-11-17 起 `SchemaForm` 支援，
`description` 顯示為欄位提示）。SEO 區段與清單內層（`items[].title／body`）在全新區段裡，沒有舊資料，維持直白命名。

### 14.3 回填：讓後台看得到現在顯示的字

不回填前台也不會變，但後台欄位會是空的，編輯者看不到「現在顯示的是什麼」。
EF migration `BackfillPageCopy`（20261117）把當日各頁 `COPY` 的定稿**快照**寫進去，隨部署在啟動時自動套用：

- **只填空欄位**（缺鍵、空白、空陣列），已有值一律不動 —— 對已經手動填過的庫也安全。
- migration 跑在區段同步器**之前**（`Program.cs`），新區段的 `PageSections` 列可能還不存在，所以 migration 自己建；
  同步器之後看到已存在就不動。
- 有 `required` 的區段（milestones／manufacturing／certificates）**不新建語系列**：只有標題的列過不了 schema 驗證，
  後台會卡在存不進去。
- 之後改 `COPY` **不會**回頭影響這支 migration，兩者從此各走各的：DB 是現值，`COPY` 是清空時的退路。
- 最初寫成 `tools/migration/` 的 API 腳本，同日改為 migration：腳本要拿正式站 token、要記得手動跑，
  而這只是約 30 列純文字（不經 API 驗證也無風險），不違反 CLAUDE.md §5.4「大型回填不得寫進 migration」。

### 14.4 連帶

- **後台區段順序改依 schema 的 `x-order`**（= 前台版面順序）。DB 的 `SortOrder` 是同步器依檔名字母序建列時給的，
  About 原本列成「認證、頁首、製造、里程碑、故事」；新區段一加進來會更亂。只有這三頁的 schema 標了 `x-order`，
  沒標的排在後面、維持伺服器順序。
- **SEO 由後台蓋過時**，`generateMetadata` 與頁面各打一次 `GET /pages/{key}` —— 同一請求內 Next 會記憶化同網址的 GET，實際只打一次。
- 頁級 JSON-LD（`webPageSchema(…, copy.meta)`）跟著用覆寫後的 SEO 值。

---

## 15. 2026-11-25：6 頁的頁頂圖搬回各自的清單畫面

§10 讓 Applications／FAQ／Insights／News／Downloads／Where to Buy 的頁頂圖可換，
但把它放在「頁面內容」裡。實際使用時，編輯者要改銷售據點的地址，點進
「頁面內容 → 銷售據點」，結果只看到一張圖，於是回報「沒有欄位可以填」。
條目本身其實在側欄的「銷售據點」裡。§10.2 預見了這個困惑，所以加了一句 hint，
但光靠一句 hint 擋不住。

**修法**：用 §7 的同一條判準，「一個單元在它露出的地方維護」。

- 共用元件 `apps/admin/src/components/PageBandPanel.tsx` 放在各清單畫面的篩選列之上：
  銷售據點、FAQ、下載、應用方案各一條；「文章」畫面放最新消息與專欄兩條。
  縮圖照前台的真實比例 16:3 顯示。
- 圖是所有語系共用的，所以沒有語系分頁。存檔時存一個語系並帶 `syncInvariantFields`。
  **「移除」後儲存＝把 `hero` 區段的各語系內容刪掉**，前台就退回 `BRAND_BANDS` 預設圖。
- 「頁面內容」清單用 `lib/pages.ts` 的 `BAND_ONLY_PAGES` 濾掉這 6 頁，剩下 6 頁。
  舊網址 `/pages/{key}` 會導向對應的清單畫面。
- **後端不動**：schema、`GET /admin/pages` 和區段的存取端點都照舊，只換了後台的入口。

---

## 16. 2026-12-18：側欄加回「網站設定」（只有資料備份）

§7.4 拿掉的「設定」是**站台常數**（聯絡資訊、社群連結），那些寫在前端，這個決定不變。
這次加回來的「網站設定」放的是另一類東西：**作用在整個站、而不屬於任何一個內容單元的操作**。
目前只有一張卡片：資料備份（[04](04-api.md) §6）。

依 §7 的判準，「一個單元在它露出的地方維護」—— 資料備份不在前台任何地方露出，
它沒有可以就地維護的位置，所以給它一個側欄項是唯一的選擇。

- 位置：側欄「系統」群組（原「帳號」，因為多了一項不是帳號的東西而改名），排在「使用者」之後。
- **只有 Admin 看得到入口**（`lib/menu.ts` 的 `adminOnly`）。這只是不顯示，授權仍在 AppRouter ——
  zip 內含個資與密碼雜湊，非 Admin 連清單都拿不到（403）。
- 日後若有其他「整站層級的操作」（例如清快取、重建 sitemap），放進這一頁，不要再開新的側欄項。
