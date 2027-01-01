<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# Android / iOS のアバタービルド調査

対象は VRChat アバターの出力。Unity 6000.0.67f1 と SDK 3.11.0-beta.3 での
[ターゲット別の実測](../Unilacrum/checks/MobileBundle/README.md)を参照。

## 実装済みの範囲

CLI とビルドサービスから Android / iOS のターゲットを Writer に渡せる。
最小構成の .vrca と、通常の Prefab の ASTC 圧縮に対応した。
材質付きアバターは .ulac まで対応し、.vrca 用の SDK シェーダー処理は未実装。
[使用例](../README.md)と [Writer の仕様](../Unilacrum/src/Unilacrum.AssetBundle/README.md)を参照。

## 調査時点の対応範囲

- [CLI](../src/cli/CommandLine.cs) の `--build-target android` と `--build-target ios` は
  [AvatarBuilder](../src/Core/AvatarBuilder.cs) から NDMF 実行時の activeBuildTarget に反映される。
  [TextureOptions](../src/Core/Animation/TextureOptions.cs) は Android / iPhone の上書きを読み、
  [ParameterSync](../src/Core/MA/ParameterSync.cs) も主端末を区別する。
- 同じ AvatarBuilder が Local Test と AvatarBundle の両方を PC に制限している。
  モバイルの .ulac 出力が可能でも .vrca 出力までは通らない。
- [LocalTest](../src/Core/VRC/LocalTest.cs) の Standard Lite と Additive 向けの分岐は
  PC のローカル確認用。[NativeShaderCompiler](../src/Core/VRC/NativeShaderCompiler.cs) の
  キャッシュも D3D11 用。これらをモバイルの本番出力に流用すると SDK の出力と異なる。

## 実装順の提案

1. Unilacrum で出力先を AvatarBundleWriter まで渡し、最小アバターの SDK 出力と
   オブジェクト、参照、型、圧縮を比較する。次に SDK の Toon Lit と画像 1 枚を追加し、
   Shader と Texture2D の書き出しを合わせる。汎用 ShaderLab 対応の規模は別に見積もる。
2. MofuRun はプロジェクトの Packages と .meta から SDK シェーダーを解決し、
   ビルド後の Material が持つテクスチャと依存シェーダーを Unilacrum に渡す。
   名前だけで許可せず、SDK の版と元の参照を照合する。欠落や対象外のシェーダーは
   材質単位で診断する。SDK のソースやコンパイル済みプログラムは同梱しない。
3. 検証できた組み合わせから AvatarBundle の制限を解除する。Local Test の制限は独立に扱う。
   Android / iOS の切り替えで importer 設定とキャッシュが混ざらないこと、
   MA の同期パラメーターと AAO 処理後の材質参照が維持されることを回帰テストに含める。

[VRChat の Android 向け制約](https://creators.vrchat.com/platforms/android/quest-content-optimization/)に従い、
Android アバターの初期対応は SDK の Mobile シェーダーに限定する想定。

## 優先順位

SDK の Build で得た Toon Lit の .vrca は、Android と iOS で Shader 4 件と依存 6 本が共通だった。
Android は全 Pass が削除されているので、まず Android の参照、プロパティ、ASTC から着手する。
iOS は Metal のプログラムが残る。独立 Writer による同等出力は別工程とし、
Unity 連携を使える環境では先に Unity 再ビルドの検証を行う。
この見積もりは 1 種類の SDK シェーダーと単純な静的メッシュでの比較に基づく。
