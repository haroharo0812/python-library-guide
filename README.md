# Python 最新ライブラリ調査ビューア

報告書「Python 最新ライブラリ調査報告書（PY-SRV-2026-001）」と別紙パラメータシートの内容を、
検索・絞り込み・再確認できる Windows Forms アプリケーションです。

| 項目 | 内容 |
| --- | --- |
| 実行環境 | Windows 11 / .NET 10 |
| データベース | SQL Server 2022 Express（`.\SQLEXPRESS` の `PyLibGuideDb`） |
| データ源 | `Python最新ライブラリ_パラメータシート_v1.0.xlsx`（15 シート・855 行） |
| 収録 | ライブラリ 472 件（29 分類）／ランタイム 7 件／出典 74 件／パラメータ 14 シート |
| 調査基準日 | 2026-09-19 |

## セットアップ

```
install.cmd
```

次の順で実行します。途中で失敗した場合は、どこで止まったかが表示されます。

1. .NET SDK と SQL Server の確認
2. `db` フォルダの `.sql` を番号順に適用してデータベースを作成
3. Release ビルド
4. パラメータシートの取り込み
5. デスクトップへのショートカット作成

## 起動

```
start.cmd
```

デスクトップのショートカットからも起動できます。

## 画面

| タブ | 内容 |
| --- | --- |
| ① ダッシュボード | 件数サマリ、分類別・最終リリース年・対応 Python のグラフ、要対応事項 7 件 |
| ② ライブラリ一覧 | 472 件。キーワード／分類／Windows 留意区分／対応 Python での絞り込み、詳細表示、CSV 出力 |
| ③ パラメータ参照 | パラメータシートの 14 枚をそのまま参照。行の全文絞り込み、CSV 出力 |
| ④ ランタイム／EOL | Python 各版のサポート期限を帯で表示。調査基準日からの残り日数 |
| ⑤ 最新版チェック | PyPI 公式 JSON API へ照会し、調査時の版数との差異を出す |
| ⑥ スターターセット | 用途別 8 種の依存構成。uv／pip／requirements.txt のコマンドを生成 |
| ⑦ 出典一覧 | 74 件。ブラウザで開く、HTTP 疎通のやり直し |
| ⑧ データ取込 | データベース準備、パラメータシートの取り込み、原典ファイルを開く |
| ⑨ 仕様更新 | 公開元から最新仕様をダウンロードし、差分を確認してから反映する |

画面の実物は [docs/screenshots](docs/screenshots) にあります。

## 「仕様更新」について

各仕様の公開元から最新の内容をダウンロードし、いま保持している調査結果との差分を出します。
取得と反映は分けてあり、差分を確認してから DB へ書き込みます。

| コード | 公開元 | 発行者 | 更新対象 |
| --- | --- | --- | --- |
| `pypi` | [PyPI JSON API](https://pypi.org/pypi/pip/json) | Python Software Foundation | ライブラリ 472 件の最新版・公開日・対応 Python・ライセンス |
| `eol` | [endoflife.date API](https://endoflife.date/api/python.json) | endoflife.date | Python 各系列の最新パッチ・初回リリース・バグ修正終了・EOL |
| `pyorg` | [python.org Downloads API](https://www.python.org/api/v2/downloads/release/?is_published=true) | Python Software Foundation | 最新パッチの裏取り（endoflife.date と突合） |
| `peps` | [PEPs API](https://peps.python.org/api/peps.json) | Python Software Foundation | 報告書が参照する PEP の状態（Final / Active / Rejected 等） |

いずれも公式または一次情報に近い**機械可読**のエンドポイントです。HTML の書式変更に影響されません。

### 使い方

1. ［接続確認］で 4 件の公開元へ到達できるか確かめる
2. ［すべて取得］（または公開元を選んで［選択した公開元から取得］）
   - 取得した生データは `data/snapshots/` に `<日時>_<コード>.json` として残る
   - この時点では DB のマスタは書き換わらない（差分を出すだけ）
3. 差分の内容を確認する（「いまの内容」と「公開元の内容」が並ぶ）
4. ［差分を反映］でマスタへ書き込む

取得に失敗したものがあると結果が「一部失敗」になり、取得できなかったパッケージ名が表示されます。
「差分なし」と取りこぼしを取り違えないためです（PyPI は 8 並列で一度取得し、失敗したものを 2 並列で 1 度だけ取り直します）。

反映するとステータスバーとダッシュボードに「仕様更新 ◯◯ 反映済」と出ます。
反映後の内容は調査基準日（2026-09-19）時点のものではないため、区別できるようにしています。
元に戻したい場合は ⑧ データ取込 でパラメータシートを再取込します。

### 対象としている PEP

報告書の本文・出典に出てくる PEP 番号を DB のテキストから拾い、その PEP だけを照会します。
番号を決め打ちしていないため、取り込むパラメータシートが変われば対象も変わります。

## 「最新版チェック」について

調査結果が今も通用するかを確かめるためのタブです。
調査時（2026-09-19）に PyPI から取得した版数と、いま PyPI が返す版数を突き合わせます。

- 判定は「一致」「新しい版あり」「調査時より古い」「取得できず」「エラー」の 5 区分
- 結果を保存すると ② ライブラリ一覧の「再取得」列と「差異ありのみ」絞り込みに反映される
- インターネット接続が必要。社内プロキシ環境では `HTTPS_PROXY` 環境変数の設定が要る

## 構成

```
PyLibGuide.slnx
src/
  PyLibGuide.Core/          ドメイン・データアクセス・取込・PyPI 照会
    Models/                 モデル
    Data/                   接続・設定・リポジトリ
    Import/                 xlsx 読み取り・取込・スターターセット定義
    PyPi/                   PyPI クライアント
    SpecUpdate/             公開元からの取得・差分検出
    Services/               版数指定子の解釈・CSV・リンク確認・コマンド生成
  PyLibGuide.App/           Windows Forms
    Controls/               配色・共通の見た目・簡易棒グラフ
    Tabs/                   8 タブ
tests/PyLibGuide.Tests/     xUnit（153 件）
tools/PyLibGuide.UiSmoke/   画面を出さずに取込・照会を確認するコマンド
db/01_schema.sql            スキーマ定義（冪等）
db/02_spec_update.sql       仕様更新機能のスキーマ（冪等）
data/snapshots/             公開元から取得した生データ
docs/設計書.md              設計書
docs/screenshots/           画面キャプチャ
```

外部パッケージは `Microsoft.Data.SqlClient` のみです。
xlsx の読み取りは `System.IO.Compression` と `System.Xml` による自前実装で、追加の依存はありません。

## コマンド

```
rem テスト
dotnet test tests\PyLibGuide.Tests\PyLibGuide.Tests.csproj

rem 画面を出さずにデータ層だけ確認する
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe verify
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe import "Python最新ライブラリ_パラメータシート_v1.0.xlsx"
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe check pip numpy anthropic

rem 公開元の到達確認・取得・反映（画面を使わずに行う）
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe spec probe
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe spec fetch eol peps
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe spec apply
tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe spec peps

rem 全タブを PNG に保存する
src\PyLibGuide.App\bin\Release\net10.0-windows\PyLibGuide.App.exe --shots docs\screenshots
```

## 設定

`src\PyLibGuide.App\appsettings.json` で変更できます。

| キー | 既定値 | 説明 |
| --- | --- | --- |
| `ConnectionString` | `.\SQLEXPRESS` の `PyLibGuideDb` | 接続先。`Connect Timeout=60` を入れている（SQL Express はログイン応答が 15 秒を超えることがあるため） |
| `ParameterSheetPath` | 空 | 空のときは実行ファイル位置から上位 8 階層を遡って既定名を探す |
| `PyPiBaseUrl` | `https://pypi.org/pypi` | 社内ミラーを使う場合に変更 |
| `HttpTimeoutSeconds` | `120` | PyPI 照会と疎通確認のタイムアウト。PyPI の JSON は全リリース履歴を含み `regex` で 7MB・35 秒に達するため、30 秒では取りこぼす |
| `SurveyBaseDate` | `2026-09-19` | 「調査基準日から◯日前」の計算に使う |
| `SnapshotDirectory` | 空 | 公開元から取得した生データの保存先。空ならリポジトリ直下の `data\snapshots` |

## 注意

- 取り込みは全件入れ替えです。PyPI 再取得の結果も消えます。
- 本アプリは初期データ源としてパラメータシートのみを使っています。報告書本文（Word / HTML）の記述は取り込んでいません。
- ⑨ 仕様更新で差分を反映すると、その項目は調査基準日時点の値ではなくなります。報告書（Word / HTML / Excel）側は書き換わりません。
- 収録内容の限界（各ライブラリの動作検証をしていないこと等）は報告書 第12章のとおりです。
