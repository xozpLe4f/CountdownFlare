# CountdownFlare

[日本語](#日本語)

A Dalamud plugin that replaces the look of the battle countdown with moving effects. It can start up to 30 seconds before the battle and show decimals. It only changes what you see on your own screen.

You can choose one of six looks and change the font, color, position, size, and more in the settings.

## Before you install

- **The FFXIV User Agreement prohibits third-party tools.** Use this at your own risk.
- This is an unofficial plugin. It has only been tested on one PC, with the Japanese game client.
- **It has not been checked with a real battle countdown yet**, only with its own samples.
- After a major game update, it may not work until a new version is released.
- The game's own countdown sounds from 5 seconds stay as they are.

## Installation

Dalamud 15.0.5.0 or later is required.

1. Type `/xlsettings` in the chat, open "Experimental", add this URL to "Custom Plugin Repositories", and save.

   ```
   https://raw.githubusercontent.com/xozpLe4f/CountdownFlare/main/repo.json
   ```

2. Type `/xlplugins` in the chat, search for "CountdownFlare", and install it.

## Usage

| Command | What it does |
|---|---|
| `/cflare` | Opens or closes the settings |
| `/cflare test` | Plays a 10-second sample |
| `/cflare on`, `/cflare off` | Shows the countdown, or goes back to the standard one |

To change the language, use "language" at the bottom left of the settings.

## Reporting a problem

Please open an [issue](https://github.com/xozpLe4f/CountdownFlare/issues) and describe what happened, with the version shown at the bottom left of the settings. Fixes are not guaranteed.

## License

[GNU Affero General Public License v3.0](LICENSE). The fonts are under the SIL Open Font License 1.1; their license texts are in [Assets](CountdownFlare/Assets).

---

## 日本語

戦闘開始カウントの見た目を、動きのある演出に置き換えるDalamudプラグインです。30秒前から表示でき、小数点も出せます。変わるのは自分の画面の見た目だけです。

6種類の演出から選べます。書体、色、位置、大きさなども、設定画面で変えられます。

### 注意

- **FF14の利用規約は、外部ツールの使用を禁止しています。** 自己責任でお使いください。
- 非公式のプラグインです。動作を確かめたのは、PC1台と日本語版のゲームだけです。
- **本物の戦闘開始カウントでの動きは、まだ確かめていません。** 確かめたのは、プラグインの見本での動きです。
- ゲームの大型アップデートの後は、修正版が出るまで使えないことがあります。
- 残り5秒からのゲーム標準の音は、そのまま鳴ります。

### 導入

Dalamud 15.0.5.0以上が必要です。

1. チャットに `/xlsettings` と入力し、「試験的機能」の「カスタムプラグインリポジトリ」に次のURLを足して、保存します。

   ```
   https://raw.githubusercontent.com/xozpLe4f/CountdownFlare/main/repo.json
   ```

2. チャットに `/xlplugins` と入力し、「CountdownFlare」を検索してインストールします。

### 使い方

| コマンド | 内容 |
|---|---|
| `/cflare` | 設定画面を開く、閉じる |
| `/cflare test` | 10秒の見本を流す |
| `/cflare on`、`/cflare off` | カウントを表示する、標準のカウントに戻す |

言語は、設定画面の左下の「language」で変えられます。

### 不具合の報告

[Issues](https://github.com/xozpLe4f/CountdownFlare/issues) に、起きたことと、設定画面の左下に出ているバージョンを書いてください。修正を約束するものではありません。

### ライセンス

[GNU Affero General Public License v3.0](LICENSE)。書体は SIL Open Font License 1.1 で、その文章は [Assets](CountdownFlare/Assets) にあります。
