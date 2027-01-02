# MofuRun-Unilacrum

Unity Editor から外部 CLI を呼び、Humanoid アバターの Local Test と Windows・Android・iOS 版のアップロードを行います。

[GitHub Releases](https://github.com/ReinaS-64892/MofuRun/releases) の `ui-v*` リリースから `MofuRun-UnityIntegration-ui-v<version>.zip` を展開し、UPM の Add package from disk で package.json を選ぶか、VPM のローカルパッケージとしてこのフォルダーを追加します。全 OS 共通で、MofuRun 本体はユーザー単位で管理します。Local Test だけなら VRChat SDK は不要です。

## 初回セットアップ

最初の Build And Test で本体や .NET Runtime が見つからないときは、MofuRun の Settings が開きます。**セットアップ** ボタンでも開始できます。

1. Unity Editor の CPU に対応する [.NET 11 Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) を確認します。SDK は不要です。Windows の「いい感じに入れて」は WinGet の `Microsoft.DotNet.Runtime.11` を実行します。インストーラーの確認が出たら内容を確認してください。「自分で入れる」と Linux・macOS の手動導入では公式ページを開き、導入後に「再確認」を押します。
2. 本体のバージョンと容量が表示されます。**ダウンロード** を選ぶと ZIP のサイズと SHA-256、展開した本体のバージョン・対象環境・コミットを確認してからインストールします。セットアップの途中でビルドを中断した場合は、完了後にもう一度 Build And Test を実行します。

**チャンネル** の既定は **自動** です。Unity Integration が正式版なら Stable、プレリリース版（`0.0.0-dev` を含む）なら Preview を使います。設定欄には「自動（Preview）」のように実際のチャンネルを表示します。Stable または Preview を明示的に選ぶと、Unity Integration が更新されてもその選択を維持します。

Stable は正式版から、Preview は正式版とプレリリース版の両方から、対応する最新バージョンを選びます。更新の動作はプロジェクトごとに EditorUserSettings に保存します。

- **最新バージョンへの更新を自動で提案**（既定オン）では、プロジェクトを開いて最初にビルドするときに、新版があれば現在のバージョンと更新先を表示します。「今回は見送る」を選ぶと、そのセッションでは再度提案しません。
- **最新バージョンへの更新を自動で行う**（既定オフ）をオンにすると、最初のビルド時に確認なしで更新します。この間は更新の提案を休止します。
- **最新バージョンが既にインストールされているなら最新版を自動で使用する**（既定オン）では、他のプロジェクトで導入した版を含め、選択中のチャンネルに合うインストール済みの最新版を使います。この設定だけがオンの場合、更新のための通信やダウンロードは行いません。
- すべてオフにすると **固定バージョン** を選べます。以前からバージョンを固定していたプロジェクトはすべてオフで引き継ぎます。固定した版がなければインストールを案内します。

リリース一覧はユーザー共通で6時間キャッシュされ、**更新を確認** で再取得できます。更新できないときはインストール済みの対応版を使います。

**インストール管理** では他のプロジェクトと共有する本体の追加・削除と使用容量の確認ができます。インストール先は次のフォルダーの `versions/<version>/<rid>` です。未使用の古い版も自動削除しません。

- Windows は `%LOCALAPPDATA%/MofuRun`
- Linux は `$XDG_DATA_HOME/MofuRun`（既定は `~/.local/share/MofuRun`）
- macOS は `~/Library/Application Support/MofuRun`

## 常駐サービス

**常駐サービスを使用** は既定でオンです。同じユーザーの同じ本体を使うプロジェクトからの要求を1つのプロセスで順番に処理します。各プロジェクトの連続保存は最後の1件だけを待機させます。サービスとはローカルの名前付きパイプで通信し、VRChat への送信は引き続き Unity 側で行います。

利用開始後は約5分ごとに生存通知を送ります。ビルドと待機要求がなく、どのプロジェクトからも10分間通知がなければ終了します。Settings でアイドル中のサービスを停止すると次回の要求で再起動します。常駐をオフにすると毎回 CLI を起動します。接続が切れたビルドを自動で再送することはありません。

開発用に `Binary~` がある場合は **同梱の開発版を使用** が優先されます。ビルドスクリプトは発行ごとに別のサービス識別子を生成します。バイナリを更新する前にサービスを停止してください。

## Tools → MofuRun

**Tools → MofuRun** で Settings が開きます。上部のバーで画面を切り替えます。

- **Main** では、待機中に候補のアバター名を確認して **TestBuild** から Local Test を開始できます。候補がないときや再生中はボタンを無効にします。ビルドやアップロード中はボタンを隠し、Unity の Progress と同じ進捗率と処理内容を表示します。NDMF パスの実行中は `NDMF / ツール名 / パス名` の形式です。
  - 先頭行に `MofuRun Server : 起動中 : 0.3.0` のようにサーバーの状態と選択中のバージョンを表示します。同梱版や非常駐設定もここで確認できます。状態確認でサービスの自動終了時刻は延びません。
  - 直近の結果にはアバター名、Success・Error・Canceled、出力先やエラーの内容、全体時間を表示します。次の処理が完了すると結果が入れ替わります。**Clear** で表示を消しても出力ファイルは残ります。スクリプトの再読み込みでも結果は消えます。
  - 全体時間には Unity での準備や確認待ち、アップロード時の送信も含みます。CLI の各工程と、NDMF が計測したツールごとのパス数・実行時間を展開して確認できます。ツール別の時間は NDMF 工程の内訳です。
  - **CLI の診断** には標準エラー、**実行ログ** には進捗の履歴を表示します。各欄の **Copy** で全文をコピーできます。
- **Upload** は既定で非表示です。Settings → 実験的機能 → **MofuRun Upload 機能の有効化** をオンにするたびに、リスクを説明する確認ウィンドウが開きます。有効化に同意すると Upload タブが表示されます。キャンセルした場合やウィンドウを閉じた場合は無効のままです。設定はプロジェクトごとに EditorUserSettings に保存されます。
- **Settings** で変更した設定は自動保存されます。
  - **VRChat Avatars 出力パス** は全プロジェクト共通のユーザー設定（EditorPrefs）です。既定のパスをそのままコピー・編集できます。Enter キーを押すか入力欄からフォーカスを外すと確定し、空欄で確定すると既定値に戻ります。参照ボタンからフォルダーを選ぶこともできます。
  - **推奨設定** から `--watch-avatars` をコピーし、Steam の VRChat の「プロパティ」→「一般」→「起動オプション」に追加して起動すると、[ローカルビルドが自動で反映されます](https://creators.vrchat.com/avatars/creating-your-first-avatar/)。
  - **未対応コンポーネント を MissingComponent として扱いビルド時に許容する** はプロジェクトごとの設定で、既定はオンです。オンの場合、 TestBuild と両方の Upload Backend で、未対応コンポーネントをビルド用の複製から NDMF が除外します。未対応の非破壊ツールの処理は反映されません。Main の「CLI の診断」で対象を確認し、アップロード前に Local Test で仕上がりを確認してください。
  - **シーン保存時に Build And Test** はプロジェクトごとのユーザー設定（EditorUserSettings）で、既定はオンです。再生中は実行しません。
  - **シーンの出力名** も同じプロジェクト設定に保存します。既定は `00-MFR-TestBuild` です。空欄にすると既定に戻ります。シーン保存または Main・Hierarchy からのビルドが成功すると、同名の `.vrca` を上書きします。出力先と名前が同じ場合は、別のアバターやプロジェクトでも同じファイルを更新します。

シーン保存時は Hierarchy の現在の選択（複数選択ならアクティブな項目）から親をたどり、最初に VRCAvatarDescriptor が見つかったオブジェクトを使います。ルートが無効でも対象です。Descriptor がない場合は選択したオブジェクト自身が有効な Humanoid の Animator を持つか確認します。

未選択の場合や選択からアバターを特定できない場合は、直近に選択したアバターを使います。対象が保存したシーンに属している場合だけ実行します。選択履歴はスクリプトの再読み込みでリセットされます。

シーン保存と Main・Hierarchy からのビルドは待機枠を共有します。ビルドやアップロード中は最後のリクエストだけが実行待ちになります。進行中の処理が終わると、リクエスト時に選ばれたアバターをその時点の状態でビルドします。待機中に選択だけを変えても対象は変わりません。

## Build And Test

Windows ではユーザーフォルダーの `AppData/LocalLow/VRChat/VRChat/Avatars` を使います。macOS では Settings または `MOFURUN_AVATARS` に出力先の絶対パスを設定してください。

手動でビルドする場合は対象を一つ選び、右クリックから **MofuRun / Build And Test** を選択します。

- Project では保存済みの Prefab をビルドし、`Prefab名.vrca` に出力します。出力先が同じ場合は、別のフォルダーにある同名の Prefab でも同じファイルを上書きします。
- Hierarchy では選択したアバターをビルドし、シーン保存時と同じ .vrca を上書きします。自動ビルドがオフでも実行できます。子を選ぶと親の VRCAvatarDescriptor を探します。過去の選択は使いません。シーン上の変更を一時 Prefab に保存してビルドします。選択範囲外のシーンオブジェクトへの参照は保持できません。

付属の .licenses.txt があれば一緒に置きます。不要になったファイルは手動で削除してください。クライアント起動とアップロードは行いません。

## 出力先

標準の Proton 環境では次のディレクトリを使用します。

```text
~/.local/share/Steam/steamapps/compatdata/438100/pfx/drive_c/users/steamuser/AppData/LocalLow/VRChat/VRChat/Avatars
```

~/.steam/steam と Flatpak の Steam も探索します。WINEPREFIX 内の drive_c/users/$USER/AppData/LocalLow/VRChat/VRChat/Avatars が存在すれば優先します。Settings が空欄の場合、Unity 起動前に環境変数 `MOFURUN_AVATARS` に指定した絶対パスが自動検出より優先されます。

## Build And Upload（実験版）

Unity 6000.0.67f1、VRChat SDK Base と Avatars が必要です。信頼できるプロジェクトでのみ使用してください。**Tools → MofuRun** の Settings で Upload を有効化し、Hierarchy でアバターのルートを選んで Upload タブを開きます。

**Upload Backend** で送信方法を選びます。

- **この Unity Editor** では投稿可能なアカウントで SDK にログインします。Windows x64・Android・iOS から 1 つ選び、Unity と SDK のターゲットを合わせます。送信後は SDK の応答または再取得で対象のパッケージの更新を確認します。
- **VRCSDK-CLI** では Settings → 実験的機能 → **VRCSDK-CLI 実行パス** の「参照…」から Linux 版の実行ファイルを選び、事前に端末でログインします。絶対パスの直接入力も可能です。設定は全プロジェクト共通で、空欄に戻すと Unity から見える PATH 上の `VRCSDK-CLI` を使います。たとえば `VRCSDK-CLI login --backend dotnet --profile 1` を使った場合は CLI プロファイルを 1 にします（既定は 0）。Unity のログイン情報は渡しません。対話入力が必要なプロファイルや追加認証には対応していません。Unity のターゲットを切り替えず、チェックした Windows → Android → iOS の順に同じ ID へ送信します。

1. ID が空なら名前、説明、サムネイルを指定します。予約を承認すると非公開 ID を取得し、名前と説明を送信します。シーンの PipelineManager に ID を書き込みます。必要ならシーンを保存してください。元の Prefab には自動適用しません。途中で中止しても予約は残ります。サムネイルは中央を 4:3 に切り抜いて 800 × 600 の PNG に変換します。
2. **Unity Editor で AssetBundle を読み戻して検査する** は初期状態でオフです。有効にした場合は各 Bundle のコンテナ、ID、リグ、メッシュ、テストマーカー、禁止コンポーネント、Missing Script と同期容量を検査します。SDK の全バリデーションを網羅していません。
3. [VRChat 利用規約第8節](https://hello.vrchat.com/legal) に基づく権利を確認し、**ビルドしてアップロード** を押します。チェックはシーン上のアバタールートごとに記憶します。送信後や別のアバターから戻ったときも保持し、同じ ID の複製には引き継ぎません。ドメインの再読み込みや Unity の再起動で解除されます。未チェックの場合、この Unity Editor では SDK の権利確認に進み、VRCSDK-CLI ではダイアログを表示して開始を取りやめます。CLI のバンドルと画像の送信にはチェック時のみ `--yes` を渡します。
4. MofuRun はシーンから一度だけ一時 Prefab を作成し、選択した各プラットフォーム用にビルドします。SDK の Build は実行しません。名前、ID、公開範囲、送信先、サイズを確認して送信します。公開中のアバターは更新後も公開されます。
5. CLI は各コマンドの成功と応答の ID を確認します。CLI の応答には所有者 ID、予約状態、プラットフォーム別の更新情報が含まれません。新規作成時の画像は最初のバンドルの後に別途送信します。失敗・中止時は後続の送信を止めます。送信済みの変更は残るため、再試行前に SDK で反映状況を確認してください。

一時ファイルは終了時に削除します。強制終了後に残る `Temp/MofuRun-*` は非公開データとして扱ってください。

## ソースからの準備

[ビルド環境](../README.md#ビルドと実行) を用意し、通常のクローン直後に MofuRun のルートで実行します。サブモジュールの初期化と CLI の発行も含みます。

```bash
./build-unity-integration.sh
```

配布版と開発版の本体には TTCE-Wgpu と DXC が標準で入ります。開発版で省く場合は `./build-unity-integration.sh --without-ttce` を実行します。どちらもソースからの生成には Python 3.11 以降、Rust と Cargo が必要です。完了時の `ln -sT` または `cp -aT` の例で、プロジェクトのパスを置き換えてください。リンクなら再ビルドがそのまま反映されます。コピーした場合は更新後に再度コピーしてください。

このスクリプトは [ネイティブビルド環境](../README.md#vrchat-の-local-test-で確認する) を使い、CLI と Linux 用シェーダーコンパイラ `mofurun-shader` を `Binary~/Linux-x86_64/` に配置します。Local Test とアップロードの両方で、`Unilacrum/native/vkd3d` の `SV_InstanceID` 修正版とパッケージ内の `BuiltinShaders~/Shaders/CGIncludes` を使います。Wine や Windows の DLL は不要です。

同じスクリプトで iOS 用の変換ツールも固定ソースからビルドし、`Binary~/Linux-x86_64/metal/` に配置します。C++ コンパイラ、CMake、Ninja が必要です。iOS 版の対応シェーダーは VRChat/Mobile の Toon Lit と Diffuse です。

シェーダー生成後の診断に `Native vkd3d:` で始まる行が出れば、C# 側のキャッシュと Linux 版コンパイラが使われています。`shader_cache.py` や `wine compile.exe` が出る場合は、パッケージを再ビルドし、Unity が参照するパスを確認してください。コピーで導入した場合はプロジェクト側のパッケージも更新します。

ビルド後に MofuRun のルートで `./src/tests/vkd3d.sh` を実行すると、Unity を起動せずに頂点・ジオメトリ・ピクセルシェーダーのコンパイルを確認できます。lilToon Fur で使う条件分岐を含むストリーム出力と `SV_InstanceID` の受け渡しも検査します。

別のヘッダーを使う場合は、Unity 起動時の `ULAC_BUILTIN_SHADERS` に Shaders/CGIncludes と license.txt の親ディレクトリを指定します。UnityCG.cginc または license.txt が見つからなければ同梱版を使います。

`VRC_PACKAGES=/path/to/Packages bash unityeditor-integration/Tests~/verify.sh` で、自作 Humanoid と模擬アカウントによる予約・生成・読み戻し・新規送信・更新・変更拒否と、模擬 VRCSDK-CLI の引数・応答を検査できます。実際の予約と送信は行いません。

## ライセンス

Editor 拡張とパッケージ定義は MPL-2.0 です（LICENSE.md）。外部プログラムの MofuRun と Unilacrum は AGPL-3.0-or-later で、依存物にはそれぞれのライセンスが適用されます。Binary~/Linux-x86_64/LICENSE と licenses を参照してください。パッチ済み [vkd3d](https://github.com/ReinaS-64892/vkd3d) は LGPL-2.1-or-later です。実行ファイルにリンクした vkd3d のコミットとライセンスは `Binary~/Linux-x86_64/licenses/vkd3d/` に記録します。

[Unity built-in shaders](https://github.com/chsxf/unity-built-in-shaders/tree/97d44605eefebf7f1a761d8ef40e05beb8a18d42/Shaders/CGIncludes) の CGIncludes は Copyright (c) 2016 Unity Technologies、[MIT ライセンス](BuiltinShaders~/license.txt) です。Unilacrum の compile.sh と同じリビジョンから無改変で収録しています。
