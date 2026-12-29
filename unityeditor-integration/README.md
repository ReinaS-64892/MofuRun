# MofuRun-Unilacrum

Linux x86_64 の Unity Editor から外部 CLI を呼び、Humanoid アバターの Local Test と Windows 版のアップロードを行います。

UPM の Add package from disk で package.json を選ぶか、VPM のローカルパッケージとしてこのフォルダーを追加します。Unity から PATH 上の dotnet を起動できるようにし、.NET 11 Runtime をインストールしてください。Local Test だけなら SDK は不要です。ソースから使う場合は、先に下記の CLI を生成します。

## Build And Test

対象を一つ選び、右クリックから **MofuRun / Build And Test** を選択します。

- Project では保存済みの .prefab を使います。
- Hierarchy ではアバターのルートを選択します。シーン上の変更を一時 Prefab に保存してビルドします。Prefab インスタンス内ではインスタンスのルートを選んでください。選択範囲外のシーンオブジェクトへの参照は保持できません。

Console に終了コードと成功時の出力先が表示されます。毎回別名で .vrca を追加し、付属の .licenses.txt があれば一緒に置きます。不要になったファイルは手動で削除してください。クライアント起動とアップロードは行いません。

## 出力先

標準の Proton 環境では次のディレクトリを使用します。

```text
~/.local/share/Steam/steamapps/compatdata/438100/pfx/drive_c/users/steamuser/AppData/LocalLow/VRChat/VRChat/Avatars
```

~/.steam/steam と Flatpak の Steam も探索します。WINEPREFIX 内の drive_c/users/$USER/AppData/LocalLow/VRChat/VRChat/Avatars が存在すれば優先します。別の Steam ライブラリなどでは Unity 起動前に環境変数 MOFURUN_AVATARS に Avatars ディレクトリの絶対パスを指定すると最優先になります。

## Build And Upload（実験版）

Unity 6000.0.67f1、Windows x64 ターゲット、VRChat SDK Base と Avatars が必要です。3.11.0-beta.1 と beta.3 で模擬送信を検証しています。信頼できるプロジェクトでのみ使用してください。

1. SDK で投稿可能なアカウントにログインします。Hierarchy でシーン上のアバターのルートを右クリックし、**MofuRun → Build And Upload...** を選びます。
2. ID が空なら名前、説明、サムネイルを指定します。予約を承認すると名前と説明が VRChat に送信されます。所有者と非公開の予約を確認して、シーンの PipelineManager に ID を書き込みます。必要ならシーンを保存してください。元の Prefab には自動適用しません。途中で中止しても予約は残り、同じ ID で再試行できます。サムネイルは中央を 4:3 に切り抜いて 800 × 600 の PNG に変換します。
3. MofuRun がシーンの一時 Prefab を `--avatar-build --surface-shaders` で処理します。SDK の Build を呼ばず、NDMF と互換前処理、Unilacrum Writer を通ったファイルをそのまま使用します。簡易シェーダーへの置換は許可しません。
4. **Unity Editor で AssetBundle を読み戻して検査する** は画面を開くたびにオフになります。有効にした場合だけ同じ Editor で Bundle を読み戻し、コンテナ、ID、リグ、メッシュ、テストマーカー、禁止コンポーネント、Missing Script と同期容量を検査します。SDK の全バリデーションを網羅していません。
5. 名前、ID、公開範囲、サイズを確認してから送信します。SDK の権利確認を通り、ビルド後のファイル変更と送信先の変更を確認して SDK の公開 API に渡します。既存アバターは公開範囲や画像を維持して Windows 版だけを更新します。公開中なら更新後も公開されます。

SDK の応答または再取得で Windows 版の更新を確認します。送信中に中断やエラーがあれば、再試行前に SDK で反映状況を確認してください。一時ファイルは終了時に削除します。強制終了後に残る `Temp/MofuRun-*` は非公開データとして扱ってください。

## ソースからの準備

[ビルド環境](../README.md#ビルドと実行) を用意し、通常のクローン直後に MofuRun のルートで実行します。サブモジュールの初期化と CLI の発行も含みます。

```bash
./build-unity-integration.sh
```

TexTransTool を使う場合は `./build-unity-integration.sh --with-ttce` を実行します。完了時の `ln -sT` または `cp -aT` の例で、プロジェクトのパスを置き換えてください。リンクなら再ビルドがそのまま反映されます。コピーした場合は更新後に再度コピーしてください。

このスクリプトは `Binary~/Linux-x86_64` に CLI とシェーダーコンパイル用のスクリプトを配置します。現在のソース版は Wine、MinGW-w64、Python 3、[パッチ済み vkd3d のビルド環境](../README.md#vrchat-の-local-test-で確認する)、プロジェクトの Packages/jp.lilxyzw.liltoon を使用します。Local Test とアップロードの両方でパッケージ内の `BuiltinShaders~/Shaders/CGIncludes` を使用します。TexTransTool には Vulkan が必要です。

現在の vkd3d では、lilToon Fur のジオメトリシェーダーを含むアバターでコンパイルに失敗することがあります。

`Unilacrum/native/vkd3d` から `SV_InstanceID` 修正済みの x64 DLL をビルドし、パッケージの `Binary~/Linux-x86_64/checks/LocalAvatar/LilToon/` に配置します。Local Test とアップロードはどちらも同梱した DLL を使い、Unity 起動時の `ULAC_D3DCOMPILER` には依存しません。ビルド後に MofuRun のルートで `./src/tests/vkd3d.sh` を実行すると、Unity を起動せずに頂点・ピクセルシェーダーのコンパイルを確認できます。

別のヘッダーを使う場合は、Unity 起動時の `ULAC_BUILTIN_SHADERS` に Shaders/CGIncludes と license.txt の親ディレクトリを指定します。UnityCG.cginc または license.txt が見つからなければ同梱版を使います。

`VRC_PACKAGES=/path/to/Packages bash unityeditor-integration/Tests~/verify.sh` で、自作 Humanoid と模擬アカウントによる予約・生成・読み戻し・新規送信・更新・変更拒否を検査できます。実際の予約と送信は行いません。

## ライセンス

Editor 拡張とパッケージ定義は MPL-2.0 です（LICENSE.md）。外部プログラムの MofuRun と Unilacrum は AGPL-3.0-or-later で、依存物にはそれぞれのライセンスが適用されます。Binary~/Linux-x86_64/LICENSE と licenses を参照してください。パッチ済み [vkd3d](https://github.com/ReinaS-64892/vkd3d) は LGPL-2.1-or-later です。ビルドした DLL の原本に対応するコミットとライセンスは `Binary~/Linux-x86_64/licenses/vkd3d/` に記録します。

[Unity built-in shaders](https://github.com/chsxf/unity-built-in-shaders/tree/97d44605eefebf7f1a761d8ef40e05beb8a18d42/Shaders/CGIncludes) の CGIncludes は Copyright (c) 2016 Unity Technologies、[MIT ライセンス](BuiltinShaders~/license.txt) です。Unilacrum の compile.sh と同じリビジョンから無改変で収録しています。
