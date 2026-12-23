<p align="center">
  <img src="FlexibleDesktopWidgets.png" width="160" alt="Flexible Desktop Widgets のアイコン">
</p>

<h1 align="center">Flexible Desktop Widgets</h1>

<p align="center">
  <a href="https://opensource.org/licenses/MIT"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="License: MIT"></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/8.0"><img src="https://img.shields.io/badge/.NET-8.0-blue.svg" alt=".NET 8.0"></a>
  <a href="#requirements"><img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-lightgrey.svg" alt="Platform: Windows 10 / 11"></a>
</p>

**Flexible Desktop Widgets** は、時計・天気・システム情報・メモなどをデスクトップ上に常駐させる Windows 向けのウィジェットツールです。

ウィジェットはまとめて移動でき、サイズや色は個別に調整できます。気に入った配置はレイアウトファイルとして保存でき、モニタ構成の変化に合わせた自動切り替えにも対応しています。

<p align="center">
  <img src="screenshot1.png" width="500" alt="デスクトップ上に並んだウィジェットのスクリーンショット">
</p>

## 🚀 主な機能

### 収録ウィジェット

| ウィジェット | 内容 |
| --- | --- |
| 時計 | デジタル時計。ローカル時刻／任意のタイムゾーンに対応し、秒の表示／非表示を切り替え可能 |
| アナログ時計 | 文字盤と針で表示。任意のタイムゾーンに対応し、秒針の表示／非表示を切り替え可能 |
| アラーム | 指定した時刻に通知。通知音を変更可能 |
| タイマー | カウントダウン、一時停止・再開、通知音 |
| ストップウォッチ | 計測、ラップ、リセット |
| カレンダー | 月表示、祝日（`holidays.json` で編集可）、今日の強調、前月／翌月／今日へ移動 |
| 天気 | 現在の天気と1〜7日間の予報。地点検索、縦／横並びに対応 |
| CPU | 使用率と動作周波数をメーター表示 |
| メモリ | 使用率と使用量をメーター表示 |
| GPU | 使用率・温度・VRAM を表示（温度と VRAM は NVIDIA のみ） |
| ディスク | ドライブごとの読み書き速度グラフと容量 |
| ネットワーク | ダウンロード／アップロード速度グラフと起動後の累計 |
| 画像 | 1枚表示、フォルダーのスライドショー、JSON プレイリスト、URL に対応 |
| ショートカット | ファイル・アプリ・フォルダー・URL をアイコンで起動 |
| メモ | 自由入力。内容は自動保存 |
| 音量 | 音量の増減とミュート切り替え |
| マイク | マイクのミュート状態の表示と切り替え |
| 明るさ | モニタの明るさの増減 |
| メディア再生 | 前へ・再生／一時停止・次へ・停止 |
| スピーカー | 再生デバイス（スピーカー）を一覧から選んで切り替え |
| 単色 | 枠や文字を持たない単色パネル。色と不透明度を指定可能 |

### ウィンドウ操作
- 通常モードでウィジェットをドラッグすると、表示中のウィジェット群がまとめて移動します。
- **レイアウト編集モード**では、ウィジェットを1つずつ個別に移動できます。
- ウィンドウの端をドラッグするとサイズを変更できます。ウィンドウサイズに合わせて、中身の文字やグラフも拡大・縮小します。
- 背景の不透明度を 0 にすると、背景色と枠線が完全に透明になり、中身だけを表示できます。
- 右クリックメニューから、ウィジェット固有の設定・「常に最前面」・「レイアウト編集モード」・レイアウトの保存／読み込み・終了を実行できます。
- 時計・アナログ時計は、右クリックメニューの「秒を表示」で秒の表示／非表示を切り替えられます。
- タスクトレイに常駐します。アイコンの右クリックから「設定…」「ウィジェットを画面内に戻す」「すべて終了」を実行でき、ダブルクリックでも設定画面を開けます。
- デスクトップ常駐型のツールウィンドウとして動作し、Alt+Tab や Win+D の影響を受けにくい設計です。

### 天気ウィジェット
- 地点名で検索するか、緯度・経度を直接指定できます。
- 表示日数は1〜7日。1日だけのときは、現在の天気に最高・最低気温も表示します。
- 日別予報は**縦並び**（既定）と**横並び**を切り替えられます。横並びでは現在の天気を左端に置き、その右へ予報を並べます。
- 15分ごとに自動更新します（インターネット接続が必要です）。
- 取得に失敗した場合は 30秒 → 1分 → 5分 と間隔を空けながら自動で再試行します。

### 画像・ショートカット
- 画像は1枚表示のほか、フォルダー内のスライドショー、JSON プレイリスト、URL に対応します。
- 切り替え間隔は3秒〜1時間、表示順は名前順・更新日時順・ランダムから選択できます。
- 画像・フォルダー・JSON・URL はドラッグ＆ドロップでも設定できます。
- URL の画像は、保存済みの画像をすぐに表示してから最新の画像へ更新します。取得できない場合は前回の画像を表示したままにします。
- JSON プレイリストはファイルの変更を監視し、保存すると自動で読み直します。
- ショートカットにはファイル・アプリ・フォルダー・URL を登録でき、クリップボードの URL をまとめて追加できます。
- ショートカットはドラッグ＆ドロップで自由に並び替えできます。右クリックメニューの「並び替え」からも、先頭・末尾や前後へ移動できます。

### 単色ウィジェット
- 枠・文字・余白を持たず、指定した色と不透明度だけで塗りつぶします。
- 右クリックの「色を設定…」から、R/G/B（各0〜255）と不透明度を指定できます。
- 設定画面の背景色欄でも `#RRGGBB` または `R,G,B` 形式で指定できます。
- 他のウィジェットより常に背面に表示され、「常に最前面」は使用できません。

### 祝日の編集
- カレンダーの祝日は `%APPDATA%\DesktopWidgets\holidays.json` で管理します（初回表示時に自動作成）。
- `"2026-01-01": "元日"` の形式で、日付の追加・名前の変更・削除ができます。削除した日は祝日ではなくなります。
- 祝日名を空白だけ（`" "` や `"　"`）にすると、日付は赤く表示されますが、下部の詳細やツールチップには表示されません。
- 振替休日・国民の休日も個別の日付として登録されています。祝日を追加・移動したときは、必要に応じて振替休日も追加してください。
- カレンダーの右クリックメニューから「祝日ファイルを開く…」「祝日を再読み込み」を実行できます。ファイルを保存すると、カレンダーにも自動で反映されます（最大30秒）。

### 設定とレイアウト
- 設定画面では、ウィジェットの表示／非表示、背景色、背景の不透明度を変更できます。
- 背景色は `#RRGGBB` のほか、`255, 128, 0` のような RGB 指定にも対応しています。
- 同じ種類のウィジェットを複数追加でき、不要なウィジェットは削除できます。
- 設定画面での変更はその場で反映され、自動で保存されます。「保存せずに閉じる」を選ぶと、画面を開いた時点の状態へ戻せます。
- 配置・サイズ・表示状態・色・最前面を**レイアウトファイル（JSON）**として保存／読み込みできます。
- モニタの枚数と拡張方向（上・下・左・右／向き問わない）ごとにレイアウトファイルを登録しておくと、構成の変化に合わせて自動で読み込んで切り替えられます（1〜12枚）。向き指定の登録がない場合は、同じ枚数の「向き問わない」登録が予備として使われます。
- モニタの自動切り替えが無効でも、モニタを外して画面外になったウィジェットは現在の画面内へ自動で戻ります。

### 保存先
| 内容 | 場所 |
| --- | --- |
| 設定 | `%APPDATA%\DesktopWidgets\settings.json` |
| 祝日（編集可） | `%APPDATA%\DesktopWidgets\holidays.json` |
| ログ（直近7日分） | `%LOCALAPPDATA%\DesktopWidgets\logs\` |
| URL 画像のキャッシュ | `%LOCALAPPDATA%\DesktopWidgets\cache\` |

天気や画像の取得に失敗したときは、ログに理由（URL・例外）が記録されます。

<a id="requirements" name="requirements"></a>

## 📋 動作要件

* **OS**: Windows 10 / 11 (64bit)
* **ランタイム**: [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
* **天気**: インターネット接続（Open-Meteo / Nominatim を利用）
* **GPU**: NVIDIA は使用率・温度・VRAM、それ以外は使用率のみ
* **画面の明るさ**: DDC/CI 対応の外部モニタ、または内蔵ディスプレイ

## 🛠️ 使い方

1. `FlexibleDesktopWidgets.exe` を起動すると、既定のウィジェットが画面右側に並びます。
2. ウィジェットをドラッグして位置を調整します。端をドラッグするとサイズを変更できます。
3. 右クリックメニューから、ウィジェット固有の設定や共通メニューを開けます。
4. 「設定…」から、ウィジェットの追加・削除、背景色・不透明度の変更ができます。
5. 個別に配置したい場合は「レイアウト編集モード」を有効にします。
6. 気に入った配置は「レイアウトを保存…」でファイルに保存できます。
7. 設定画面の「モニタの枚数・向きに合わせて自動で切り替える」を有効にし、枚数と向き（または向き問わない）ごとにレイアウトファイルを登録すると、モニタ構成が変わったときに自動で読み込まれます。

### ⌨️ 主な操作

| 操作 | 説明 |
| --- | --- |
| ドラッグ（通常モード） | ウィジェット群をまとめて移動 |
| ドラッグ（レイアウト編集モード） | ウィジェットを1つずつ移動 |
| 端をドラッグ | サイズ変更（中身も拡大・縮小） |
| 右クリック | ウィジェット固有メニュー／共通メニュー |
| 右クリック → 設定… | 設定画面を開く（ウィジェットの追加・削除、背景色・不透明度） |
| 右クリック → 常に最前面 | ウィジェットを最前面に固定 |

## 📦 インストール / 開発

### インストール方法

1. [Releases](../../releases) から最新の ZIP ファイルをダウンロードします。
2. ダウンロードした ZIP ファイルを任意の場所に展開します。
3. 展開したフォルダー内の `FlexibleDesktopWidgets.exe` を実行します。

### ビルド方法

1. [Visual Studio 2022](https://visualstudio.microsoft.com/ja/vs/) または [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) をインストールします。
2. リポジトリをクローンします。

   ```bash
   git clone https://github.com/OtabiHirohito/FlexibleDesktopWIdget.git
   cd FlexibleDesktopWIdget
   ```

3. ビルドします。Visual Studio で `FlexibleDesktopWidgets.csproj` を開いてビルドしても同じです。

   ```bash
   dotnet build FlexibleDesktopWidgets/FlexibleDesktopWidgets.csproj
   ```

4. 実行ファイルは `FlexibleDesktopWidgets/bin/Debug/net8.0-windows/FlexibleDesktopWidgets.exe` に出力されます。

### プロジェクト構成

| パス | 役割 |
| --- | --- |
| `FlexibleDesktopWidgets/WidgetRegistry.cs` | 収録ウィジェットの登録（種類 ID・既定サイズ・生成処理） |
| `FlexibleDesktopWidgets/WidgetManager.cs` | ウィンドウ群の生成・配置・レイアウト・モニタ切り替え |
| `FlexibleDesktopWidgets/WidgetWindow.xaml(.cs)` | 共通ウィンドウ（移動・リサイズ・中身の拡大縮小・メニュー） |
| `FlexibleDesktopWidgets/Widgets/` | 各ウィジェット本体（1種類につき `.xaml` と `.xaml.cs`） |
| `FlexibleDesktopWidgets/Settings.cs` | 設定モデルと `settings.json` の読み書き |
| `FlexibleDesktopWidgets/SettingsWindow.xaml(.cs)` | 設定画面（表示・背景色・不透明度、ウィジェット追加削除、モニタ別レイアウト） |
| `FlexibleDesktopWidgets/LayoutFile.cs` | レイアウトファイル（JSON）の保存・読み込み |
| `FlexibleDesktopWidgets/MonitorUtil.cs` | モニタの枚数・拡張方向の取得 |
| `FlexibleDesktopWidgets/TrayIcon.cs` | タスクトレイのアイコンとメニュー |
| `FlexibleDesktopWidgets/ClockTimeZone.cs` | 時計・アナログ時計共通のタイムゾーン処理 |
| `FlexibleDesktopWidgets/JapaneseHolidays.cs` | 祝日ファイルの読み込みと既定祝日の生成 |
| `FlexibleDesktopWidgets/WeatherCodes.cs` | WMO 天気コードのアイコン・日本語表示 |
| `FlexibleDesktopWidgets/BrushUtil.cs` | 共通のブラシ生成 |
| `FlexibleDesktopWidgets/NativeMethods.cs` | Win32 API の定義 |

## 🤝 寄付について

このソフトを気に入っていただけた場合は、よろしければ以下の寄付先へのご支援をご検討ください。

<sub>本ソフトおよび制作者は、リンク先の組織とは一切関係がございません。</sub>

* [寄付先一覧](https://otabihirohito.github.io/DonationDirectory/)
* [ランダム寄付先](https://otabihirohito.github.io/DonationDirectory/random.html)

## 📄 ライセンス

このプロジェクトは **MIT ライセンス** のもとで公開されています。詳細は [LICENSE.txt](LICENSE.txt) をご覧ください。

---

Created by 大度寛仁 / X (Twitter): [@OtabiHirohito](https://x.com/OtabiHirohito)
