<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# VPM パッケージの調査と採用範囲

NDMF のビルドパスを持ち、上流ソースをそのライセンスに従って無改変で取り込めるツールを優先しています。アバターの階層、表情、メッシュ、マテリアルの変換を中心に、入力からビルド後の `.ulac` まで検証できるものを選びました。エディターでの手作業、プロジェクトへの変更、アップロードを主目的とする機能は対象外です。

調査した 21 URL のうち 20 件で VPM の `packages` を確認しました。表の件数は調査時点のパッケージ ID 数で、延べ 219 件、重複を除くと 209 件です。複数バージョンのある ID は各リポジトリで 1 件と数えています。掲載だけでは OSS かどうかやビルドへの対応を判断できません。候補欄のツールは未導入です。

| 調査先 | ID 数 | 取り込んだ機能・依存関係 | 今後の調査候補・備考 |
|---|---:|---|---|
| [nadena](https://vpm.nadena.dev/vpm.json) | 4 | NDMF、Modular Avatar | |
| [anatawa12](https://vpm.anatawa12.com/vpm.json) | 14 | Avatar Optimizer | |
| [rs64](https://vpm.rs64.net/vpm.json) | 9 | TexTransTool、TexTransCore、TTCE-Wgpu、lilToon NDMF Utility | |
| [Hai](https://hai-vr.github.io/vpm-listing/index.json) | 28 | Prefabulous Universal、Prefabulous for VRChat の一部 | Animator As Code 依存のパスは未導入 |
| [kurotu](https://kurotu.github.io/vpm-repos/vpm.json) | 4 | | VRCQuestTools はプラットフォーム変換のため対象外 |
| [lilxyzw](https://lilxyzw.github.io/vpm-repos/vpm.json) | 11 | lilAnythingReplacer、lilOutlineSmoother、lilNDMFMeshSimplifier、lilToon のマテリアル処理 | |
| [Meshia.MeshSimplification](https://ramtype0.github.io/Meshia.MeshSimplification/index.json) | — | | API ドキュメントの検索用インデックス。VPM は下の ramtype0 を参照 |
| [suzuryg](https://suzuryg.github.io/vpm-repos/vpm.json) | 1 | FaceEmo の Disabler 2 種 | |
| [rerigferl](https://rerigferl.github.io/vpm/vpm.json) | 7 | Shader Fallback Overwriter | |
| [enitimeago](https://enitimeago.github.io/vpm-repos/index.json) | 2 | Non-Destructive MMD（Make It MMD） | |
| [tliks](https://tliks.github.io/vpm-repos/index.json) | 9 | AO Material Editor、Overall NDMF Mesh Simplifier | |
| [hhotatea](https://hhotatea.github.io/AvatarPoseLibrary/index.json) | 1 | | AvatarPoseLibrary |
| [nadena プレリリース](https://vpm.nadena.dev/vpm-prerelease.json) | 4 | | 通常版と同じ ID。ソースの取得先は共通 |
| [ramtype0](https://ramtype0.github.io/VpmRepository/index.json) | 2 | Meshia.MeshSimplification | |
| [nekobako](https://vpm.nekobako.net/index.json) | 6 | Blend Shape Modifier、Bone Weight Modifier、Blink Suppressor、Gesture Weight Smoothing | |
| [pukosrv](https://vpm.pukosrv.net/) | 13 | Texture Replacer、TexStackEditor、Material Property Sync、Material Shadow Sync | TexStackEditor は Git の `main` の v1.6.0 を固定 |
| [Narazaka](https://vpm.narazaka.net/index.json) | 90 | Set Active on Build、Add PB Collider、Exclude Child Bones、Add Material Slots、Change Render Queue、Floor Adjuster | |
| [FaceTune](https://tliks.github.io/facetune-release/index.json) | 1 | FaceTune | |
| [kb10uy](https://kb10uy.github.io/vrc-repository/index.json) | 9 | | Declavatar |
| [Limitex](https://vpm.limitex.dev/index.json) | 2 | | Avatar Compressor |
| [azukimochi](https://azukimochi.github.io/vpm-repos/index.json) | 2 | Light Limit Changer for MA v1 | |

上記の一覧に加えて、[P-Angel’s Stealers Utility](https://github.com/ReinaS-64892/ReinaS-P-Angels-Stealers-Utility) のビルド用コンポーネント 4 種、Hide On Upload、Blend Shape Clamper を GitHub から取り込んでいます。

## バージョンと動作の確認

- [サブモジュール一覧](../.gitmodules) に取得先を登録し、MofuRun のコミットで各依存のリビジョンを固定しています。`./fetch.sh` は `upstream/` の未コミットの変更を検査し、必要なサブモジュールを初期化・更新します。VPM の最新版への自動更新や入力プロジェクトへのインストールは行いません。
- [追加の NDMF パッケージ](../README.md#追加の-ndmf-パッケージ) に対応する機能、バージョン、ライセンスと制約をまとめています。ビルド出力の `licenses` に上流のライセンス文書をコピーします。
- [ビルド](../README.md#ビルドと実行) 後、`dotnet run -c Release --no-build -- --list-components` で認識するスクリプトを確認できます。`dotnet run -c Release --project src/tests -- --packages` で追加ツールを使ったビルドと再読込を検証します。

## 入れ子のサブモジュールを HTTPS で取得する場合

通常のビルドには `./fetch.sh` で取得する範囲で十分です。上流の開発用に入れ子の依存も必要な場合は、MofuRun のルートで以下を実行します。上流の `.gitmodules` にある GitHub の SSH URL を、このコマンドの実行中だけ HTTPS に置き換えます。

```sh
git -c url.https://github.com/.insteadOf=git@github.com: submodule update --init --recursive -- upstream
```
