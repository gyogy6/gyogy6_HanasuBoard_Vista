# はなすボード（Windows Vista 版）

![はなすボード](icon.png)

1 台の PC で、耳が聞こえない人とお世話をする人が、インターネットなしで会話するためのアプリです。無料です。

## ダウンロード

- Firefox か Chrome で開く：<https://github.com/gyogy6/gyogy6_HanasuBoard_Vista/releases/latest/download/HanasuBoard-Vista.exe>
- Internet Explorer では開けません。そのときは、ほかの PC でダウンロードし、USB メモリで渡してください。
- 入れ方と使い方は [はじめに](はじめに.md)。印刷用は `はじめに.html`（ダウンロードしてブラウザで開く）。

## 入れ方（Vista の PC で 3 回の操作）

1. USB メモリを差して開く（インターネットから保存したときは、保存した場所を開く）。
2. 「はなすボード」をダブルクリック。「セキュリティの警告」が出たら「実行」。
3. 「この PC に入れますか」で「入れる」。デスクトップに「はなすボード」ができます。

## できること

| 機能 | 内容 |
|---|---|
| 声 → 文字 | Windows の日本語音声認識を、PC の中だけで使います |
| 書く | 文字・手書き・定型文（31 文、追加・編集可） |
| 画面 | ひとつの画面 / 向かい合わせ（上半分が逆さま）、文字の大きさ 3 段階 |
| 記録 | 会話を残す期間（ずっと / 1日 / 7日 / 30日）、すべて消す |

## 動く環境

- Windows Vista（日本語版）。追加で入れるものはありません（Vista に入っている .NET Framework 3.0 で動きます）。
- 声を文字にするには、日本語の音声認識とマイクが要ります。無い PC でも、文字・手書き・定型文で会話できます。
- Windows 11 でも動きます（.NET Framework 3.5 機能が必要）。

## 安心して使うために

- 通信するコードはありません。声も文字も PC の外に出ません。
- 会話・手書き・定型文は `%LOCALAPPDATA%\HanasuBoard` に、Windows のユーザーごとの暗号化（DPAPI）で保存します。
- できないこと：日本語の読み上げ、スクリーンショットの防止。
- Windows Vista は Microsoft のセキュリティ更新が終わっています。できるだけインターネットにつながずに使ってください。

## 自分でビルドする

Windows 10 / 11 で、.NET Framework 3.5 機能を有効にして実行します（Visual Studio は不要です）。

```
powershell -File build.ps1 -Test
```

`build\HanasuBoard-Vista-<版>.exe` と、USB メモリ用の `build\usb\` ができます。`-Test` で自動確認（`build\selftest\selftest.txt`）も行います。
