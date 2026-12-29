# MofuRun-Unilacrum

Linux x86_64 の Unity Editor で、Humanoid アバターを VRChat の Local Test に追加します。

UPM の Add package from disk で package.json を選ぶか、VPM のローカルパッケージとしてこのフォルダーを追加します。Unity から PATH 上の dotnet を起動できるようにし、.NET 11 Runtime をインストールしてください。SDK と別途の MofuRun、Unilacrum チェックアウトは不要です。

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

## 外部ツール

lilToon のコンパイルには同梱の Linux 版 vkd3d（glibc 2.38 以上）を使用します。Wine、MinGW、Microsoft D3DCompiler、ULAC_D3DCOMPILER の設定は不要です。プロジェクト内の Packages/jp.lilxyzw.liltoon、Bash、Python 3.8 以上、curl、tar を用意してください。ビルトインシェーダーのヘッダーは必要時に取得します。手元の Shaders/CGIncludes と license.txt の親ディレクトリを ULAC_BUILTIN_SHADERS に指定することもできます。TexTransTool には Vulkan が必要です。

## ライセンスと同梱物

Editor 拡張とパッケージ定義は MPL-2.0 です（LICENSE.md）。Binary~/Linux-x86_64 は Unity のインポート対象から外した外部プログラムです。MofuRun (e37b68e) と Unilacrum (57e0b4e) は AGPL-3.0-or-later で、依存物にはそれぞれのライセンスが適用されます。Binary~/Linux-x86_64/LICENSE と Binary~/Linux-x86_64/licenses を参照してください。

同梱の vkd3d は LGPL-2.1-or-later です。[上流のソース](https://codeberg.org/vkd3d/vkd3d/src/commit/3d463080636327108bfed063deb0e3dc80181362) に licenses/vkd3d-instance-id.patch を適用した版（0bc80c35）を使用しています。著作権表示、著者一覧、ライセンス本文は Binary~/Linux-x86_64/licenses/vkd3d-* にあります。

再ビルドする場合は、上記ソースにパッチを適用したディレクトリで次を実行してください。最後のコマンドはパッケージ内のコンパイル用ライブラリを更新します。

```sh
autoreconf -if
./configure --disable-tests --disable-demos CFLAGS="-O2 -std=gnu11 -fno-math-errno"
make
bash /path/to/unityeditor-integration/Binary~/Linux-x86_64/checks/LocalAvatar/LilToon/build-native.sh "$PWD"
```

ラッパーの再ビルドには C コンパイラと patchelf を使います。実行時は同じフォルダーに置いた共有ライブラリを動的に読み込みます。
