<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# Android / iOS のアバタービルド調査

対象は VRChat アバターの出力。Unity 6000.0.67f1 と SDK 3.11.0-beta.3 での
[ターゲット別の実測](../Unilacrum/checks/MobileBundle/README.md)を参照。

## 実装済みの範囲

CLI とビルドサービスから Android / iOS のターゲットを Writer に渡せる。
最小構成の .vrca と、通常の Prefab の ASTC 圧縮に対応した。
Android の .vrca は VRChat/Mobile の Toon Standard、Toon Lit、Diffuse、MatCap Lit、Bumped Diffuse、Standard Lite に対応する。
[使用例](../README.md)と [Writer の仕様](../Unilacrum/src/Unilacrum.AssetBundle/README.md)を参照。

## Android の材質変換

[AvatarBuilder](../src/Core/AvatarBuilder.cs) でターゲットを選び、NDMF 実行後の材質と
画像参照を [SceneBinding](../src/Core/VRC/LocalTest.cs) から Unilacrum に渡す。
プロジェクトの .meta から GUID を解決し、`Packages/com.vrchat.base/Runtime/VRCSDK/Sample Assets/Shaders/Mobile`
以下のファイル名、Shader 名、2D テクスチャ宣言、Fallback を照合する。SDK のバージョン番号は固定していない。
SDK のソースやコンパイル済みプログラムは同梱しない。

Toon Lit、MatCap Lit、Bumped Diffuse、Standard Lite は Mobile/Diffuse を参照し、さらに組み込みの
Legacy Shaders/Diffuse と VertexLit に依存する。同じ Shader は直接参照と依存先で共有する。
SDK の Android Avatar Build に合わせて Pass を空にし、プロパティ、キーワード、依存参照を残す。
Standard Lite は画像 8 件、色 2 件、数値 13 件の宣言を照合する。
材質で有効なキーワードは、SDK の宣言と Android 用のキーワード表にあるものを保持する。
PC の Local Test 用シェーダーや D3D11 のキャッシュは使わない。

## Android Local Test

`--local-test --build-target android` では Humanoid と `.android.vrca` の出力名を使う。
[実機での比較](../Unilacrum/checks/MobileBundle/README.md#android-の-local-test)では
Standard Lite の自作アバターを SDK 版と MofuRun の試作版で読み込めた。
Google Play 版での手動転送は `adb push` だけで一覧に反映された。

## iOS の Metal 出力

Linux 版 Unity 6000.0.67f1 の iOS Build Support で
`BuildPipeline.IsBuildTargetSupported` は true、描画 API は Metal だった。
`-batchmode -nographics -buildTarget iOS` で、自作の単一 Pass を BuildPipeline から、
各 Mobile シェーダーを材質 1 個に割り当てた自作アバターを SDK の Build から出力した。

| 入力 | Shader 数 | Pass 数 | プログラム参照数 | 頂点 | フラグメント |
|---|---:|---:|---:|---:|---:|
| 自作の単色描画 | 1 | 1 | 6 | 1 | 1 |
| Toon Lit | 4 | 8 | 486 | 94 | 67 |
| Standard Lite | 4 | 8 | 564 | 106 | 81 |
| Toon Standard | 4 | 10 | 738 | 123 | 102 |

依存先を含む。頂点とフラグメントの列は、Shader ごとに同じ `m_BlobIndex` の重複を除いた合計。
LZ4 展開後、参照された全プログラムに Metal 標準ライブラリと各ステージの MSL 宣言を確認した。
今回のデータでは `MTLB` マーカーは検出されなかった。自作例では頂点とフラグメントの
パラメーターがそれぞれプログラムとは別のレコードを参照していた。

Linux 上で自作の単色描画とテクスチャ描画の HLSL を glslangValidator の
`-D -V` でステージ別に SPIR-V に変換し、spirv-val を通した。
Naga 30.0.2 で MSL 2.1 を出力し、頂点属性と色出力、定数バッファ、
テクスチャ、サンプラーの割り当てを確認した。リソースの割り当ては明示し、
`fake_missing_bindings` を無効にした。Apple のコンパイラと実機では未検証。

### Unilacrum の実装と検証

[Unilacrum の変換処理](../Unilacrum/src/Unilacrum.Prefabs/ShaderLabCompiler.Metal.cs) は
[固定した Khronos のツール](../Unilacrum/native/metal/README.md) を使い、
プロジェクトの VRCSDK の CGPROGRAM を glslang で SPIR-V に変換する。
spirv-opt で未使用のメンバーを除き、SPIRV-Cross で iOS 向け MSL 2.1 と
リフレクション情報を生成する。頂点属性や定数バッファの配置は変換結果から取得する。
Toon Lit は SDK の vert と frag を使う。Diffuse の Surface Shader は入口を補い、
SDK の surf、LightingLambertVRC_GI、LightingLambertVRC を呼び出す。
ビルトインのヘッダーは PC と同じ `ULAC_BUILTIN_SHADERS` の設定を使う。
変換に失敗したときはビルドを停止する。

各 Shader の ForwardBase 1 Pass に頂点とフラグメントのプログラムを 1 組書き、
3 つのハードウェアティアで共有する。組み込みのフォールバック 2 件は変換済みの Mobile/Diffuse を共有する。
SDK の全バリアント、影、追加ライトは未対応。ほかの Mobile 材質はエラーとする。
VQT の Material Swap で Toon Lit に変換した場合も .vrca の出力を確認した。
再検証には `MOFURUN_TEST_MOBILE_SHADERS` に SDK の Mobile シェーダーディレクトリを
指定し、`dotnet run -c Release --project src/tests` を実行する。

Linux 版 Unity 6000.0.67f1 で自作 Prefab に SDK の Toon Lit と Diffuse を設定し、
MofuRun の `--avatar-check --build-target ios` で出力した。
`AssetBundle.LoadFromFile` で読み込み、両方の Shader 名、1 Pass、
16×16 の ASTC 6×6 画像、5 mip、スケール (2, 3) を確認した。
この検証では iOS 端末の GPU 上でプログラムを実行していない。

## 残る確認

- パーティクルなどは未対応。追加時は SDK 出力で依存と宣言を確認する。
- 法線と MatCap の画像を割り当てた材質の実機描画、アップロード時の受理は未確認。
- iOS での描画とサーバーの受理は未確認。Local Test と Unity 連携からの iOS 送信は未対応。
