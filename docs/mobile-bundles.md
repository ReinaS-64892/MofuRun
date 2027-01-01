<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# Android / iOS のアバタービルド調査

対象は VRChat アバターの出力。Unity 6000.0.67f1 と SDK 3.11.0-beta.3 での
[ターゲット別の実測](../Unilacrum/checks/MobileBundle/README.md)を参照。

## 実装済みの範囲

CLI とビルドサービスから Android / iOS のターゲットを Writer に渡せる。
最小構成の .vrca と、通常の Prefab の ASTC 圧縮に対応した。
Android の .vrca は VRChat/Mobile の Toon Lit、Diffuse、MatCap Lit、Bumped Diffuse、Standard Lite に対応する。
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

## 残る確認

- Toon Standard、パーティクルなどは未対応。追加時は SDK 出力で依存と宣言を確認する。
- 法線と MatCap の画像を割り当てた材質の実機描画、アップロード時の受理は未確認。
- iOS の SDK 出力には Metal プログラムが残る。材質付きアバターは .ulac まで対応する。
