# MofuRun

MofuRun は **NDMF と OSS の NDMF ツールを使ってアバターをビルドするための CLI** です。Unilacrum の ScenePackage（`.ulac`）を読み、NDMF が各ツールのビルドパスを実行した結果を新しい `.ulac` に書き出します。現在は Modular Avatar（MA）と Avatar Optimizer（AAO）、特に AAO の Trace and Optimize を重点的にサポートしています。

UnityEngine・UnityEditor の互換 API と VRCSDK スタブは、上流のソースをコンパイルし、ビルド結果を生成・保存・検証するのに必要な範囲に限ります。OSS の C# ソース、公開仕様、テスト用アセットに基づいて実装しており、Unity、UnityEditor、VRCSDK のインストールや DLL は必要ありません。対応機能と制約は [実装範囲](#実装範囲)、開発時の判断基準は [AGENTS.md](AGENTS.md) を参照してください。

## GitHub Actions の配布物

[Releases](https://github.com/ReinaS-64892/MofuRun/releases) では CLI を `MofuRun-<version>-<rid>.zip` で配布します。対象は linux-x64、linux-arm64、win-x64、win-arm64、osx-x64、osx-arm64 です。Release 構成で ReadyToRun と Server GC を有効にし、シェーダーコンパイラ、インクルードとライセンスを同梱します。実行には同じアーキテクチャの .NET 11 Runtime が必要です。TTCE-Wgpu の Rust コアと DXC は本体に標準で同梱します。

Unity 連携は全環境共通の `MofuRun-UnityIntegration-ui-v<version>.zip` を展開し、直下の `package.json` を Unity から開きます。本体は別途インストールします。[Unity 連携の説明](unityeditor-integration/README.md) を参照してください。

[Release](.github/workflows/release.yaml) は push したタグに応じて Unity 連携と CLI を個別に公開します。両者のバージョンは独立しています。

- `ui-v0.3.0` は Unity 連携の ZIP と、その直下に収録したバージョン `0.3.0` の `package.json` を公開します。CLI のビルドは実行しません。
- `cli-v1.2.0` は [CI](.github/workflows/ci.yml) のビルドとテストを経て、6環境の CLI と SHA-256・サイズ・サービスのプロトコル番号を含む `manifest.json` を公開します。
- どちらも接頭辞に続けて99文字以内の SemVer を指定します。`ui-v0.3.0-beta.1` や `cli-v1.2.0-rc.1` はプレリリースになります。`+build.7` などのビルド情報はバージョンの比較やプレリリース判定に影響しません。

Unity 連携の公開後、`ReinaS-64892/vpm.rs64.net` に `add_new_version` イベントでリポジトリ名とタグを通知します。MofuRun の Actions Secret `VPM_REPO_TOKEN` には通知先にイベントを送信できるトークンを設定してください。通知に失敗しても公開済みの Release は残ります。

main、プルリクエスト、手動実行では両方の ZIP と Unity 連携の `package.json` を Artifacts に保存します。Unity 連携には開発版の `0.0.0-dev`、CLI には `0.0.0-dev.g<コミットID>` を使います。リポジトリの `package.json` は開発版のままにし、タグのバージョンは配布物にだけ反映します。

CI は環境ごとに [TTCE-Wgpu の Rust コアと DXC](.github/workflows/ttce.yml) を別々にキャッシュし、配布用の FBX ライブラリとシェーダーコンパイラも再利用します。固定したソースやビルドスクリプトが変わると該当分を作り直します。Linux x64 のテストは他の環境の DXC ビルドを待たずに開始します。

macOS 版はどちらも Apple Silicon ランナーでビルドします。Intel 版はクロスコンパイルし、Rosetta で CLI とシェーダーコンパイラをテストします。テスト用の x64 .NET ランタイムは配布物に含めません。

## ビルドと実行

Linux で .NET 11 SDK、Git、Bash、C コンパイラ、curl、Python 3.11 以降、Rust と Cargo を用意します。材質付き iOS ビルドと Unity 連携のビルドには C++ コンパイラ、CMake と Ninja も必要です。Linux Arm64 の DXC も CMake と Ninja を使います。通常の `git clone` 後、リポジトリのルートで目的に合うコマンドを **どちらか一つ** 実行します。

| 用途 | コマンド | 完了後 |
|---|---|---|
| CLI | `./build-cli.sh` | `src/cli` で `dotnet run -c Release --no-build -- --help` |
| [Unity 連携](unityeditor-integration/README.md#ソースからの準備) | `./build-unity-integration.sh` | 表示されたリンクまたはコピーの例で Unity プロジェクトの `Packages/` に配置 |

Linux ではビルド開始時にコマンドやヘッダーなどを確認し、不足分を表示します。Arch Linux では不足分に対応する `sudo pacman -S --needed ...` も表示します。自動インストールは行いません。キャッシュを利用できる場合もあるため、通常のビルドは警告後も続行します。ビルドに失敗した場合は、開始時に検出した不足分と導入方法をログの末尾に再表示します。次のコマンドは確認だけを行い、不足があれば終了コード 1 を返します。

```sh
./build-cli.sh --check-deps
./build-unity-integration.sh --check-deps  # vkd3d の依存関係も確認
```

Unity 連携には [vkd3d のビルド環境](#vrchat-の-local-test-で確認する) も必要です。どちらのコマンドも [TTCE-Wgpu](#textranstooltextranscore-と-ttce-wgpu) を標準でビルドします。アバタービルドには TTCE-Wgpu が必要です。Linux で物理 GPU を使わない場合は Mesa Lavapipe を用意し、実行コマンドの先頭に `./with-lavapipe.sh` を付けます。

両方のスクリプトが `./fetch.sh` で Unilacrum と `upstream/` の各サブモジュールを固定コミットに揃え、`./build-ufbx.sh` で FBX・OBJ インポーターをビルドします。さらに `./build-openexr.sh` で公式 OpenEXR と Imath のソースを取得し、SHA-256 を照合してから CMake と Ninja でビルドします。Unilacrum のみ再帰的に取得します。別の Unilacrum を使う場合は環境変数 `Uni` に絶対パスを指定します。`dotnet msbuild src/cli/MofuRun.csproj -getProperty:Uni` で参照先を確認できます。

CLI でリポジトリ直下の `avatar.ulac` を処理する例です。

```sh
(cd src/cli && dotnet run -c Release --no-build -- ../../avatar.ulac ../../built.ulac)
```

実行ファイルから親ディレクトリをたどり、`MofuRun.slnx` のある場所を基準にします。実行ファイルをリポジトリ外に移した場合は `Uni` を指定するか、`~/Unilacrum` を用意してください。

### ソリューションとアセンブリ

[MofuRun.slnx](MofuRun.slnx) には CLI、ライブラリ、検証用プロジェクトが含まれます。CLI とその依存先だけをビルドするには `dotnet build src/cli/MofuRun.csproj -c Release` を使います。既定の実行ファイルは `src/cli/bin/Release/net11.0/MofuRun` です。

| アセンブリ | 担当範囲 |
| --- | --- |
| [MofuRun](src/cli/MofuRun.csproj) | CLI の引数、ヘルプ、出力、終了コード。Core を呼び出す |
| [MofuRun.Core](src/Core/MofuRun.Core.csproj) | ScenePackage との変換、ビルドの実行、診断、公開 API、Unilacrum 用の PSD インポーター |
| [MofuRun.Compatibility](src/Compatibility/MofuRun.Compatibility.csproj) | UnityEngine、UnityEditor、VRCSDK の互換 API とシーンごとの一時状態 |
| [MofuRun.EditorSupport](src/EditorSupport/MofuRun.EditorSupport.csproj) | CLI で省略したツール固有の画面・プレビュー、旧版 MA のメモリ上のパラメータ記録、AAO の診断コールバック |
| [MofuRun.NDMF](src/NDMF/MofuRun.NDMF.csproj) | NDMF のビルド処理、プラットフォーム、Animator Services |
| [MofuRun.ModularAvatar](src/MA/MofuRun.ModularAvatar.csproj) | MA のコンポーネントとビルドパス |
| [MofuRun.AvatarOptimizer](src/AAO/MofuRun.AvatarOptimizer.csproj) | AAO のコンポーネント、Trace and Optimize などのビルドパス |
| [PrefabSafeSet](src/AAO/PrefabSafeSet/PrefabSafeSet.csproj) | AAO の Prefab 用コレクション。上流が名前で検索する `com.anatawa12.avatar-optimizer.internal.prefab-safe-set.editor` としてビルド |
| [MofuRun.TexTransTool.Runtime](src/TTT/Runtime/MofuRun.TexTransTool.Runtime.csproj) | TTT のコンポーネント、実行処理、TTCE とのインターフェイス |
| [MofuRun.TexTransTool](src/TTT/MofuRun.TexTransTool.csproj) | TTT の NDMF プラグイン、MA・AAO 連携、TTT-PSDImporter |
| [MofuRun.PASU](src/PASU/MofuRun.PASU.csproj) | P-Angel’s Stealers Utility のミラー、パーティクル、設定コピー、AFK 用 FX |
| [MofuRun.FaceEmo](src/FaceEmo/MofuRun.FaceEmo.csproj) | FaceEmo の NDMF 用 Blink Disabler と Tracking Control Disabler |
| [MofuRun.FaceTune](src/FaceTune/MofuRun.FaceTune.csproj) | FaceTune の表情・メニュー・VRChat 向け FX 生成 |
| [MofuRun.LilToonUtility](src/LNU/MofuRun.LilToonUtility.csproj) | lilToon NDMF Utility のビルドパス |
| [MofuRun.LilToon](src/LilToon/MofuRun.LilToon.csproj) | 上記が使用する lilToon のマテリアル処理 |
| [Narazaka の各ツール](src/Narazaka/) | 1 パッケージごとにランタイムと NDMF パスを 1 つのアセンブリに収録 |
| [nekobako の各ツール](src/Nekobako/) | メッシュ、ウェイト、まばたき、ジェスチャーを処理する個別アセンブリ |
| [LilAnythingReplacer](src/LilAnythingReplacer/)・[LilOutlineSmoother](src/LilOutlineSmoother/) | 参照の置換と輪郭線用の頂点カラー |
| [ShaderFallbackOverwriter](src/ShaderFallbackOverwriter/)・[TextureReplacer](src/TextureReplacer/) | VRChat 用のフォールバック設定とテクスチャの置換 |
| [MofuRun.TexStackEditor](src/TSE/MofuRun.TexStackEditor.csproj) | TexStackEditor のレイヤー合成、テクスチャの置換、ビルド用コンポーネントの除去 |
| [MofuRun.FBXUV](src/FBXUV/MofuRun.FBXUV.csproj) | FBX UV Texture Transfer の外部レイヤーと NDMF の検証パス |
| [MofuRun.TTCE](src/ttce/MofuRun.TTCE.csproj) | TexTransCore、TTCE-Wgpu、Rust ビルドで生成される C# バインディング |
| [MofuRun.TexTrans.RuntimeSupport](src/TexTransSupport/Runtime/MofuRun.TexTrans.RuntimeSupport.csproj) | 互換 API と TexTransCore の間の型・テクスチャ変換 |
| [MofuRun.TexTrans.EditorSupport](src/TexTransSupport/Editor/MofuRun.TexTrans.EditorSupport.csproj) | TTT のプレビュー代替、TTCE-Wgpu の初期化・解放、テクスチャ入出力 |
| [MofuRun.Unilacrum](src/unilacrum/MofuRun.Unilacrum.csproj) | Unilacrum のソースを取り込む内部用の入出力アセンブリ |

各ツールのプロジェクトは、サブモジュールで固定した上流の C# ソースだけをコンパイルします。[Upstream.targets](src/Upstream.targets) がパッケージ外のソースの混入をビルド時に検査します。互換 API の公開メンバーを上流が呼び出し、逆に互換 API から上流の処理が必要なときは Core の [BuildPackages](src/Core/BuildPackages.cs) が処理を渡します。

### 追加の NDMF パッケージ

[VPM の調査先と採用範囲](docs/VPM.md) をもとに、OSS リポジトリからビルドに関係するソースとライセンスを選んでいます。入力プロジェクトへのパッケージのインストールは不要です。次のプラグインは登録済みのスクリプト GUID がアバターにあるときだけ実行します。

- [Hide On Upload](https://github.com/Meatwo310/hide-on-upload) 1.0.0（MIT）はコンポーネントを付けた GameObject をビルド時に非アクティブにします。
- [Blend Shape Clamper](https://github.com/LuiStudio/VRC-Blend-Shape-Clamper) 1.0.0（MIT）は指定した表情の変形量に上限を設け、メッシュの頂点差分、初期ウェイト、FX のキーフレームを調整します。対象のシェイプに複数フレームがある場合は上流パスで同名の登録が重複するため、単一フレームのシェイプを指定してください。
- [P-Angel’s Stealers Utility](https://github.com/ReinaS-64892/ReinaS-P-Angels-Stealers-Utility)（MIT）は位置の反転、パーティクルの最大数・半径・放出レートの調整、設定のコピー、AFK 時のマテリアル切り替えを行います。コピーの検証対象は ParticleSystem 同士です。縮小テクスチャはデコード済みの RGBA 画素から作成します。クリップボード、サムネイル編集などのエディター拡張は含みません。
- [FaceEmo](https://github.com/suzuryg/face-emo/tree/1.7.0) 1.7.0（MIT）はまばたきの無効化と、FX の目・口のトラッキング制御の解除に対応します。表情作成 UI やプロジェクトの書き換えは行いません。
- [FaceTune](https://github.com/aoyonn/FaceTune/tree/ed60392bea9a8c37308321002ab9d29205ed80ab) 0.2.3（MPL-2.0）は表情、ジェスチャー、パラメーター、メニューを生成します。旧形式の表情データはビルド時に移行しません。自動生成のメニューアイコンには CPU で変形後のメッシュ、ベースカラーとアルファを描画します。シェーダー固有の光源処理やエフェクトは含みません。
- [ReinaS の lilToon NDMF Utility](https://github.com/ReinaS-64892/ReinaS-lilToonNDMFUtility) 1.0.0（MIT）はプロパティの統一、正規化、未使用テクスチャの除去に対応します。マテリアルの判定と除去には [lilToon](https://github.com/lilxyzw/lilToon) 2.4.1（MIT）の関数を使います。正規化パスが使う色補正、グラデーション、各種マスクのベイクは CPU 上で RGBA32 に書き出します。シェーダーが宣言していないプロパティの除去は AAO に任せます。

次のツールは [往復テスト](src/tests/AvatarToolTests.cs) と [マテリアルのテスト](src/tests/MaterialToolTests.cs) で生成結果を確認しています。

| パッケージ | バージョン | ライセンス | 対応範囲 |
|---|---|---|---|
| [Prefabulous Universal](https://github.com/hai-vr/prefabulous-universal) | 2.3.0-beta.1 | MIT | UV タイル、ポリゴン削除、Bounds、Probe Anchor、テクスチャ置換、表情の別名と Face Tracking Extensions 用シェイプの生成 |
| [Prefabulous for VRChat](https://github.com/hai-vr/prefabulous-avatar) | 2.2.1 | MIT | アバターのスケール変更、表情の一括同期、空の表情メニューとパラメーター、FX の初期化、Base・Action の差し替え。往復確認済みはスケール変更 |
| [Make It MMD](https://github.com/enitimeago/make-it-mmd) | 1.2.1 | MIT | 顔の Body への改名、表情のマッピング、FX レイヤーの削除と Write Defaults の有効化 |
| [lilNDMFMeshSimplifier](https://github.com/lilxyzw/lilNDMFMeshSimplifier) | 0.3.0 | MIT | 同梱の UnityMeshSimplifier によるメッシュの簡略化。静的メッシュで検証 |
| [Meshia.MeshSimplification](https://github.com/RamType0/Meshia.MeshSimplification/tree/3.3.1) | 3.3.1 | MIT | Meshia Mesh Simplifier と Cascading の対象指定、スキン付きメッシュの三角形数削減 |
| [Overall NDMF Mesh Simplifier](https://github.com/aoyonn/OverallNDMFMeshSimplifier) | 0.1.2 | MIT | Renderer ごとの目標三角形数に従って Meshia を実行 |
| [Light Limit Changer for MA](https://github.com/Azukimochi/LightLimitChangerForMA) | 1.14.4 | MIT・CC0 | lilToon の明るさの上下限、リセット、FX カーブ、メニューアイコン。色温度・彩度のベイク、他のシェーダーは未検証 |
| [Material Property Sync](https://github.com/puk06/MaterialPropertySyncCore) | 1.1.5 | MIT | シェーダー情報に基づく指定プロパティの同期 |
| [Material Shadow Sync](https://github.com/puk06/MaterialShadowSync) | 1.0.4 | MIT | Material Property Sync のパスを使った lilToon の影設定の同期 |
| [AO Material Editor](https://github.com/aoyonn/AO-Material-Editor) | 0.1.0-beta.17 | MPL-2.0 | 単一マテリアルの数値プロパティの上書きとシェーダー変更。旧形式の移行や外部のシェーダー編集ツールとの連携は含まない |

Meshia の簡略化には上流の C# コードを使います。Unity.Mathematics、Collections、Burst のパッケージや DLL は取り込みません。ビルドに必要なベクトル演算とバッファ操作を互換層で実装し、Meshia のジョブを同期実行します。[往復テスト](src/tests/AvatarToolTests.cs) では八面体を 8 三角形から 4 三角形に減らし、UV、ボーンウェイト、ブレンドシェイプを確認します。大規模なメッシュでの性能や Unity 上の出力との数値一致は未検証です。

シェーダーの変更先には、宣言を解決できるプロジェクト内のシェーダーと、Unity 組み込みの `Standard`、`Mobile/VertexLit`、`Particles/Standard Unlit` を指定できます。組み込みシェーダーは共通の GUID と個別のファイル ID を `.ulac` に保存します。Android / iOS の `.vrca` には各プラットフォームで対応する VRCSDK の `VRChat/Mobile/*` を指定してください。シェーダー変更だけでは VRCSDK のシェーダーに自動変換されません。

生成したマテリアルにもビルド後のシェーダー参照とテクスチャスロットを保存します。参照先の Texture2D が見つからないスロットには `externalTexture` として GUID、ファイル ID と型を残します。再ビルド時には同じ GUID の画像を再解決します。ツールが明示的に空にしたスロットの参照は破棄します。Local Test では最適化後のマテリアルに残った未解決スロットの数を表示し、シェーダーの既定値を使います。

[VRCQuestTools 3.0.4](https://github.com/kurotu/VRCQuestTools/tree/v3.0.4)（MIT）のうち、以下のコンポーネントに対応します。[往復テスト](src/tests/QuestToolsTests.cs) でビルド後の階層、参照、メッシュ、アニメーションを検証しています。

| コンポーネント | 対応範囲 |
|---|---|
| Platform Target Settings | Auto は `--build-target pc` で PC、`android` と `ios` で Android を選択。明示指定は VQT の処理にのみ適用 |
| Platform GameObject Remover | MA の処理前にプラットフォーム別に削除。非アクティブな子も対象 |
| Platform Component Remover | 指定したコンポーネントを削除。残る PhysBone の Collider 参照と Network ID を整理 |
| Network ID Assigner | 全ターゲットの Generating で PhysBone の所有オブジェクトに階層パスから採番。既存 ID を維持し、衝突時は次の空き番号を使用。Avatar Converter Settings の Assign Network IDs でも有効 |
| Vertex Color Remover | 全ターゲットで有効なコンポーネントの共有メッシュから頂点色を削除。Include Children で非アクティブな子も対象 |
| Converted Avatar | ルートにある場合、PC を含む全ターゲットの Optimizing で非対応コンポーネントを警告して削除。マテリアルの再変換は行わない |
| Fallback Avatar | 検出時の警告のみ。アップロード後のフォールバックタグ更新は未対応 |
| Mesh Flipper | ポリゴン削減前後の反転と両面化 |
| Material Swap | モバイル向けの明示的な置換を Renderer とアニメーションクリップに適用。置換先には Android 出力に対応する SDK シェーダーを使用 |
| Avatar Converter Settings | アバターのルートに配置。Android 向けのマテリアル変換、余分なスロットと頂点色の除去、MA の制約変換、非対応コンポーネントの除去、旧形式の Dynamics 保持リスト、メニューアイコンの処理 |
| Material Conversion Settings | ルートの既定設定とマテリアル別の指定。Avatar Converter Settings がルートにある場合はそちらを既定設定に使用 |
| Menu Icon Resizer | サブメニューを含むアイコンの縮小・削除とモバイル向けの圧縮形式の指定 |

自動変換では Standard と lilToon を入力に、VQT のマテリアル生成コードを実行します。既定は **VRChat/Mobile/Toon Standard** です。Toon Lit、MatCap Lit、既存マテリアルへの置換も選択できます。個別の指定は Material Conversion Settings、Material Swap、Avatar Converter Settings の順で優先します。NDMF の実行段階は Auto で Optimizing になり、Transforming も明示できます。PC 向けの自動変換は行いません。

[上流のプラグイン定義](upstream/VRCQuestTools/Packages/com.github.kurotu.vrc-quest-tools/Editor/NDMF/VRCQuestToolsNdmfPlugin.cs) と全 14 パスを無改変でコンパイルし、VQT コンポーネントがある場合に NDMF が実行順を決定します。AAO 後のテクスチャ形式チェックでは非対応・未知の形式を警告します。PC では上流の既定設定に従いチェックを省略します。

[AvatarConverter](upstream/VRCQuestTools/Packages/com.github.kurotu.vrc-quest-tools/Editor/Models/VRChat/AvatarConverter.cs)、[VRChatAvatar](upstream/VRCQuestTools/Packages/com.github.kurotu.vrc-quest-tools/Editor/Models/VRChat/VRChatAvatar.cs)、MaterialWrapperBuilder も上流ソースを直接使用します。シェーダーの分類、変換設定の優先順位、余分なスロットの整理、AnimationClip・BlendTree・Controller の複製と差し替えは VQT が処理します。MofuRun は [SDK 互換処理](src/EditorSupport/QuestToolsConversion.cs) と [生成マテリアルの出力](src/Core/MaterialBinding.cs) を担当します。Network ID は出力時に削除済みの PhysBone を整理し、未採番の所有オブジェクトには通常の連番を割り当てます。

対象は NDMF のメモリ上での変換です。手動変換による Unity アセット保存、プレビュー、SDK の Performance Rank 事前評価は対象外です。UTS2、Arktoon、Sunao、Poiyomi、VirtualLens2、パーティクル系の変換クラスもコンパイルしますが、専用シェーダーの CPU ベイクや出力先シェーダーには未対応のものがあります。VirtualLens2 と Final IK 本体は実行しません。

Android のバンドル作成には、プロジェクトの VRCSDK に対応するシェーダーが必要です。SDK の Toon Standard を使った自作アバターの出力検査は `dotnet run -c Release --project src/tests -- --vqt-android /path/to/UnityProject` で実行できます。プロジェクトのアバターやシーンは使用しません。

VQT の通常の縮小は TTCE 上で段階的に縦横を半分にします。LNU の色・数値・アルファマスクの正規化と、lilToon の単純な色乗算にも TTCE を使います。

[CPU で実行する専用のベイク処理](src/Compatibility/QuestToolsBaking.cs) は VQT 3.0.4 の `Standard`、`lilToon`、`lilToon/Emission`、`Multiply`、`Swizzle`、`MetallicSmoothnes` を実装しています。[画素比較テスト](src/tests/QuestToolsBakingTests.cs) では Unity 6000.0.67f1（Linear、Vulkan）で元のシェーダーを実行した結果を使います。CPU 版では異方性フィルタリングを再現しないため、縮小時などに画素値が異なる場合があります。

lilToon の `Hidden/ltsother_baker` は[第2・第3レイヤーの合成](src/Compatibility/LilToonLayers.cs)に対応します。アニメーションは先頭フレームを使用し、デカールの境界と MSDF の微分は隣接画素から近似します。[法線マップ縮小](src/Compatibility/NormalMapDownsample.cs)は VQT の `NormalMapDownsample.compute` 専用で、RGB または DXT5nm の入力から線形 RGB を生成します。影ランプは CPU 版の `Hidden/ltsother_bakeramp` で生成します。影を使用せず SDK の Flat ランプも利用できない場合は白いテクスチャを使用します。

入力はビルドするアバターを直接指定します。VRChat SDK の [プラットフォーム別アップロード設定](https://creators.vrchat.com/avatars/per-platform-avatar-overrides/) はビルド後にエディター専用コンポーネントとして除去します。

[Narazaka の VPM リポジトリ](https://vpm.narazaka.net/index.json) からは次のパッケージ（Zlib）に対応します。[往復テスト](src/tests/NarazakaTests.cs) で設定値や生成した参照を検証しています。

| パッケージ | バージョン | 確認している処理 |
|---|---|---|
| [Set Active on Build](https://github.com/Narazaka/set-active-on-build) | 0.1.0 | Resolving と Optimizing でのオブジェクトと Renderer の切り替え |
| [Add PB Collider](https://github.com/Narazaka/AddPBCollider) | 0.1.1 | 指定した PhysBone へのコライダー参照の追加 |
| [Exclude Child Bones](https://github.com/Narazaka/ExcludeChildBones) | 1.0.1 | 子の移動、親とスケールの制約、同名オブジェクトの回避 |
| [Add Material Slots](https://github.com/Narazaka/AddMaterialSlots) | 1.0.1 | アバター内のパスで指定した Renderer へのマテリアル枠の追加 |
| [Change Render Queue](https://github.com/Narazaka/ChangeRenderQueue) | 1.1.0 | シェーダー情報を持つマテリアルの枠別の描画順、同じ素材から作った複数の設定の保持 |
| [Floor Adjuster](https://github.com/Narazaka/FloorAdjuster) | 1.1.2 | Armature と Hips の補正、Skeletal Floor Adjuster による Humanoid のスケール変更、視点の調整 |

[nekobako の VPM リポジトリ](https://vpm.nekobako.net/index.json) からは次のパッケージ（MIT）を取り込んでいます。[往復テスト](src/tests/NekobakoTests.cs) はメッシュの変形量とウェイト、FX と制約の参照を確認します。

| パッケージ | バージョン | 対応範囲 |
|---|---|---|
| [Blend Shape Modifier](https://github.com/nekobako/BlendShapeModifier) | 1.2.1 | サンプリング、合成、軸とマスクによる絞り込み |
| [Bone Weight Modifier](https://github.com/nekobako/BoneWeightModifier) | 1.2.2 | ボリュームとマスク、Bone Weight Binder、静的メッシュのスキニング |
| [Blink Suppressor](https://github.com/nekobako/BlinkSuppressor) | 1.0.2 | まばたき用のジオメトリの分割、VRCScaleConstraint と FX の生成 |
| [Gesture Weight Smoothing](https://github.com/nekobako/GestureWeightSmoothing) | 0.3.1 | パラメーターの置換とスムージング用コントローラーの結合 |

Blend Shape Modifier と Blink Suppressor の設定をアニメーションする場合は、対象の型名とプロパティを含むクリップが入力の `.ulac` に必要です。プロジェクトの `.anim` から読み取れるバインディングは Unilacrum の対応範囲に限られます。

マテリアルや描画に関わる次のパッケージにも対応します。[往復テスト](src/tests/MaterialToolTests.cs) で置換後の画像、頂点カラー、マテリアルのタグを確認できます。

| パッケージ | バージョン | ライセンス | 対応範囲 |
|---|---|---|---|
| [lilAnythingReplacer](https://github.com/lilxyzw/lilAnythingReplacer) | 1.1.0 | Zlib | 対象階層のシリアライズされた参照の置換。MofuRun で解決できるアセットとコンポーネントが対象 |
| [lilOutlineSmoother](https://github.com/lilxyzw/lilOutlineSmoother) | 1.1.0 | Zlib | 近接頂点の法線を使った輪郭線の平滑化、マスクからの幅設定 |
| [Shader Fallback Overwriter](https://github.com/Rerigferl/shader-fallback-overwriter) | 1.0.0-beta.1 | MIT | シェーダー情報を持つマテリアルへの `VRCFallback` タグの設定 |
| [Texture Replacer](https://github.com/puk06/Texture-Replacer) | 2.0.9 | MIT | `ReplacementDefinitions` に従い Renderer のマテリアルを複製してテクスチャを置換 |
| [TexStackEditor](https://github.com/puk06/TexStackEditor/tree/507e230221692eaa0018ad5f63beee0b2d6d898b) | 1.6.0（`main`） | MIT | TTCE-Wgpu でフォルダー内のレイヤーを合成し、Renderer のマテリアルに反映 |
| [FBX UV Texture Transfer](https://github.com/gokoukotori/FbxUVTextureTransferForUnity/tree/9e169b0c190e3073efa5c897dfee7d838d9a9e23) | 0.2.0-beta.14 | MPL-2.0 | TSE・TTT の外部レイヤーとして通常・メイク・目・ボディの転写を実行 |

### NDMF の実行と Core の役割

パスの順序と拡張コンテキストの開始・終了は、上流の `PluginResolver` と `BuildStepPlan` が決めます。Core の [NdmfBuildSteps](src/Core/NDMF/NdmfBuildSteps.cs) はその計画に沿って `BuildContext` のステップ実行 API を呼び、最後に `Finish()` でビルドを完了します。これらの内部 API はプロジェクト設定の `InternalsVisibleTo` で参照しています。

上流の `AvatarProcessor.ProcessAvatar` は、読み込み済みの全アセンブリからプラグインを探し、拡張の切り替えとパスの本体をまとめて実行します。Core がステップごとに呼び出す理由は主に次の 2 点です。

- **プラグインの選択**　[BuildPackages](src/Core/BuildPackages.cs) はプラグインを生成する前に同梱アセンブリに絞ります。TTT のコンポーネントがない場合は、TTT を除外します。
- **シーン参照の保存**　NDMF の `AnimatorServicesContext` は終了時にパス変換表を破棄します。AAO の `ObjectMappingContext` は Unity オブジェクトを更新しますが、`.ulac` 内だけにある参照は処理できません。Core は終了直前に対応関係を取得し、アニメーションやレンダラーの参照に反映します。上流の `BuildEvent` はビルド開始、パス実行後、ビルド終了を通知するため、このタイミングは取得できません。

このほか、Core はコントローラーの変更検出、MA によるルート Animator 削除時の復元、AAO の診断記録などをパスの前後で行います。[実行テスト](src/tests/NdmfExecutionTests.cs) は NDMF が通知した実行順と上流の解決結果を照合し、ホストが公開した別のプラグインが生成されないことも検査します。

### Core を使う

.NET からは [MofuRun.Core](src/Core/MofuRun.Core.csproj) を参照し、次のようにビルドできます。CLI と同じく出力には新しいパスを指定します。エディターの状態をプロセス内で共有するため、ビルドは順番に実行してください。

```cs
var report = MofuRun.AvatarBuilder.Build("avatar.ulac", "built.ulac",
    new MofuRun.AvatarBuildOptions
    {
        TraceAndOptimize = true,
        Dump = MofuRun.AvatarBuildDump.AvatarOptimizer
    });
```

`report` には指定した診断情報が JSON で返ります。診断を指定しなければ `null` です。失敗時は例外が送出されます。CLI での引数解釈、標準出力、終了コードへの変換は [CommandLine.cs](src/cli/CommandLine.cs) が担当します。

### TexTransTool、TexTransCore と TTCE-Wgpu

[TTT-ReinaSAdditionalBlending](https://github.com/ReinaS-64892/TTT-ReinaSAdditionalBlending) の4種類のブレンドモード（`LinearLightShine`、`ColorOverride`、`AlphaSubtract`、`MaskAlphaOverride`）も同梱します。キーのプレフィックスは上流の定義どおり `RenaSAdditionalBlending/` です。

TTT はプレリリースを使います。[TTT 1.1.0-beta.9](https://github.com/ReinaS-64892/TexTransTool/tree/v1.1.0-beta.9) と [TTC 0.3.0-beta.2](https://github.com/ReinaS-64892/TexTransCore/tree/v0.3.0-beta.2) を組にして固定しています。TTT のデカール処理などが使う `TriangleVertexIndices` は TTC 0.2.0 にはありません。

[TTCE-Wgpu 0.2.0 の VPM 依存宣言](https://github.com/ReinaS-64892/TTCE-Wgpu/blob/cbe610c3c991fdb18c64fd3b8ec19d5c9ddb44d2/TTCE-Wgpu/UnityPackageMetaData/package.json) は TTC `^0.2.0` で、上記の beta は宣言範囲外です。MofuRun は TTC と TTCE-Wgpu の C# ソースを直接コンパイルし、上流の Rust コアと合わせて動作を検証します。上流のソースや依存宣言は変更しません。

Linux x86_64 では [TexTransCore](https://github.com/ReinaS-64892/TexTransCore) の計算を [TTCE-Wgpu](https://github.com/ReinaS-64892/TTCE-Wgpu) と Mesa Lavapipe を使って CPU 上で実行できます。Rust、Cargo、Python 3、curl、Vulkan ローダー、Mesa の CPU ドライバー（Arch Linux の `vulkan-swrast`、Debian 系の `mesa-vulkan-drivers`）を用意します。Arch Linux で依存ライブラリと `vulkaninfo` が揃っていれば、`./setup-lavapipe.sh` で pacman のパッケージをハッシュ検証し、システムにインストールせず `obj/lavapipe` に展開できます。

```sh
./build-ttce.sh
dotnet build MofuRun.slnx -c Release
./with-lavapipe.sh dotnet run -c Release --project src/tests -- --ttce
./with-lavapipe.sh dotnet run -c Release --project src/tests -- --ttt
./with-lavapipe.sh ./src/cli/bin/Release/net11.0/MofuRun avatar.ulac built.ulac --project ./Project
```

上流の TTCE-Wgpu は Cargo.lock を追跡していないため、[src/ttce/Cargo.lock](src/ttce/Cargo.lock) で Rust コアとバインディング生成の依存関係を固定します。`build-ttce.sh` は Rust コアをビルドし、ネイティブビルド時の C# バインディングが、[バインディング単体の生成処理](src/ttce/bindings/generate.py) の出力と一致することを確認します。両方で同じ上流の `build.rs` を実行します。`dotnet build` 単独でも `obj/ttt/bindings/` に `TTCEWgpuRustCore.g.cs` を生成します。DXC は Linux x64 と Windows では Microsoft のアーカイブをハッシュ検証して取得し、Linux Arm64 と macOS では固定コミットからビルドします。ネイティブライブラリを追加・更新したら .NET プロジェクトを再ビルドしてください。ドライバーの JSON を直接指定する場合は環境変数 `LAVAPIPE_ICD` を使えます。`--ttce` テストはアダプター情報を標準エラーに出し、`AlphaMultiply` と TTC 0.3 系の `ClipPostScreen` を上流の Wgpu コンテキストで実行して、全画素の RGBA 値を検査します。さらに `RenderTexture` の拡大、sRGB 変換、コピー、読み戻しを 3×1 の出力で確認します。

初回のアバタービルド開始時に TTCE-Wgpu デバイスを作り、同じプロセスの後続ビルドで再利用します。デバイスのない環境ではビルドを開始できません。MA のアイコン縮小などの通常の `Graphics.Blit` と、AAO の `MergeTextureHelper`・`MergeTextureHelperV2` は TTCE で実行します。AAO のアトラスは矩形ごとに描画し、直前の入力が同じ不変の画素データなら再転送を省きます。ビルドスレッドから順にコマンドを記録し、CPU に画素が必要になったときに読み戻します。

[TexTransTool](https://github.com/ReinaS-64892/TexTransTool)（TTT）の NDMF プラグインは、ビルド用コンポーネントがあるときだけ有効にします。TTT のコンポーネントは上流の探索規則に従い、アバタールートの子以下に配置してください。

`--ttt` は合成データを使って NDMF の各パスを実行し、出力を再読込して画素値や参照を検査します。[テスト](src/tests/TexTransTests.cs) には、MA Material Setter と Material Swap が参照するマテリアルへの描画、Tile Atlas Breaker による 2×2 のタイルからの UV・サブメッシュ復元、Modification Only Tag の付いたオブジェクトの除去、Photoshop Gradation Map と Clip Post Screen の描画も含みます。

小画像と行のバイト数が 256 の倍数でない画像は、読み戻し時だけ領域を広げてから元の範囲を切り出します。グラデーションは色と透明度を別々に評価し、[Fixed](https://docs.unity3d.com/ja/6000.0/ScriptReference/GradientMode.Fixed.html) と [PerceptualBlend](https://docs.unity3d.com/ja/2023.1/ScriptReference/GradientMode.PerceptualBlend.html) にも対応します。

TTT の Inspector、プレビュー、Unity 用の描画バックエンド、旧セーブデータの移行は対象外です。`--list-components` は GUID から識別できる型の一覧です。各コンポーネントで使える設定と検証範囲は異なります。

[ExternalToolAsLayer](https://github.com/ReinaS-64892/TexTransTool/blob/v1.1.0-beta.9/Runtime/MultiLayerImage/SpecialLayer/ExternalToolAsLayer.cs) の Image と Grab には TTCE の描画先を共有する Linear な `RenderTexture` を渡します。通常の `Graphics.Blit`、レベル 0 の `Graphics.CopyTexture`、`GL.Clear`、`ReadPixels` に対応します。任意の Material や ComputeShader は実行できません。外部レイヤーの実装はビルドに組み込んだものだけが対象で、入力のスクリプトや DLL は読み込みません。対応する実装がない場合は上流が警告し、空のレイヤーになります。[外部レイヤーの往復テスト](src/tests/ExternalLayerTests.cs) はテスト専用のコンポーネントを使い、Grab が受け取る画素と合成後のアルファ値を確認します。

### TexStackEditor（TSE）

`TSELayerStack` の `TargetTexture` に置換対象を指定し、子階層に `TSETextureLayer` と `TSELayerFolder` を配置します。TTT のコンポーネントがなくても TSE は上記の TTCE-Wgpu を使います。上流の Transforming パスで MA・TTT の後に合成し、Optimizing パスで AAO より前にコンポーネントを除去します。

TSE の main にある TextureBuilder が呼び出す `Graphics.Blit` と 2 本の ComputeShader を TTCE で実行します。シェーダーは [TSE の TTCE 版](https://github.com/puk06/TexStackEditor/tree/2cfcabace569ccec2f6c61bd0263ebbfb67fad3f/Editor/ComputeShaders/TTCE) の MIT ライセンスの `.ttcomp` を [TexTransSupport](src/TexTransSupport/Editor/) に同梱しています。合成結果の幅と高さは有効なレイヤーの各辺の最大値です。小さい画像や行境界のそろわない画像は読み戻し時だけ余白を追加します。

`--ttt` の[往復テスト](src/tests/MaterialToolTests.cs)では、フォルダーの不透明度を指定した合成結果とコンポーネントの除去を Trace and Optimize の有無の両方で確認します。

### FBX UV Texture Transfer

Unity で保存済みの転写設定を使います。通常・メイク・目・ボディのいずれかの転写コンポーネントと、次のどちらかの外部レイヤーを同じ GameObject に配置します。

- TSE では `TSELayerStack` 配下の `TSEExternalToolLayer` を使います。
- TTT では `MultiLayerImageCanvas` 配下の `ExternalToolAsLayer` を使います。

外部のモデル、Prefab、メッシュや画像を参照する場合は、`--project` または `--assets` で元のアセットと `.meta` を参照できるようにします。保存後にメッシュが変わり、領域のハッシュが一致しない場合は、Unity 側で領域を設定し直してください。

CLI では [TTT の互換性判定](src/EditorSupport/TexTransToolCompatibility.cs) に固定版のパッケージ情報と外部レイヤー用の描画先の対応状況を渡します。転写用シェーダーと PixelProcess は上流から移植した [MPL-2.0 の TTCE シェーダー](src/TexTransSupport/Editor/FBXUVRaster.ttcomp) で実行します。`--ttt` の[往復テスト](src/tests/TransferTests.cs)は合成した四角形メッシュと Prefab を使い、両ツールでの画素値、パス順、コンポーネントの除去、メッシュ不一致や PNG のアルファ無効時の失敗を確認します。

### TTT の PSD インポーター

インポート中の `System.Diagnostics.Debug.Assert` は標準エラーに記録して処理を続けます。パーサーが読み取れなかった調整レイヤーは上流の処理に従うため、成功したキャンバスでも表示が異なる場合があります。インポーターから例外が伝わった場合は、そのアセットの失敗として記録します。

`--project` または `--assets` で原本と `.meta` を参照できる状態にします。`.psd` と `.psb` のキャンバス展開では、`.meta` の `ScriptedImporter.script` が TTT を指す場合、または `importerOverride` に対応する TTT の型名または Unity で確認済みの型ハッシュが指定された場合に、固定した TTT-PSDImporter の `OnImportAsset` を呼び出します。`TextureImporter` のみの場合や、他のスクリプト、型を判別できないハッシュ形式の指定は TTT として展開しません。生成したキャンバスにインスタンスごとの上書きを適用し、TTT のパスが必要な画像とマスクを読み込みます。標準の TextureImporter が選択された場合、Texture2D 参照には保存済みの合成画像を使います。通常の探索と Local Test では、以前のキャンバスを指す Prefab インスタンスは警告して省きます。`--full-scan` では参照エラーとして報告します。

CLI の探索では、登録した Prefab インポーターを子プロセスで実行します。異常終了時は、該当する入力のエラーと終了コードを記録して残りの探索を続けます。FBX・OBJ のモデル読み込みは探索プロセス内で行います。バッチのビルドはアバターごとに別プロセスです。

Unilacrum をホストにする場合は [接続テスト](src/integration/Program.cs) のように `Unilacrum.Prefabs` と `MofuRun.Core` を参照し、利用するインポーターを明示します。

```cs
var resolver = new Unilacrum.Prefabs.PrefabResolver(
    projectPath, new MofuRun.TexTransToolPsdImporter());
var expanded = resolver.Flatten("Assets/Avatar.prefab");
```

`Unilacrum.Importers.IPrefabImporter` の入出力は原本ごとの `PrefabImportContext` と、展開済みの単一ルートを持つ ScenePackage のストリームです。MofuRun は上流の登録名、階層、型、順序を渡します。Unilacrum は FBX と共通の `ImportedObjectIds` を使い、GameObject、Transform、各コンポーネント、サブアセットに fileID を割り当てます。インスタンス内の ID 変換も共通です。登録名を含める ScriptedImporter と FBX では元のキーが異なります。

展開後のキャンバスには原本の GUID とサブアセットの fileID が残ります。展開を先に行った場合も、TTT のビルドが完了するまで PSD または PSB の原本が必要です。対応範囲は上流パーサーと実装済みの TTT レイヤーに依存します。入力プロジェクト内のインポーターや DLL はロードしません。

### インポートのキャッシュと並列化

既定では次の中間データをユーザー別に LZ4 圧縮して保存します。保存したデータには
元アセットの内容が含まれるため、共有・配布には注意してください。

| 対象 | 再利用する内容 | キーに含む入力 |
| --- | --- | --- |
| 画像 | チャンネル変換、リサイズ、ミップマップ生成後の RGBA | 原本と対象プラットフォームを反映したインポート設定 |
| FBX・OBJ | ufbx が生成したシーン | 原本、ファイル名、.meta、同梱のネイティブブリッジ、メッシュ専用か全体か |
| TTT の PSD / PSB | キャンバスの ScenePackage、サブアセットの ID、レイヤーとマスクの参照情報 | 原本、ファイル名、.meta、GUID、TTT とパーサー |

画像の画素、TextureImporter の設定、FBX、PSD はそれぞれ独立したキャッシュバージョンを持ちます。
変換規則や保存形式を変更したときは `src/Core/ImportCache.cs` の該当バージョンを上げます。
ジョブや Animator など互換 API のビルドだけでは再生成しません。
ソースの内容を SHA-256 で照合します。画像の名前、GUID、サンプラー設定などは
ビルドごとに割り当て、FBX の外部参照もその都度解決します。TTT は描画するレイヤーの
画素を引き続き原本から読みます。NDMF の実行結果や合成済みの画像は保存しません。

- Linux では `$XDG_CACHE_HOME/MofuRun/imports/v1`（未設定・相対パスなら `~/.cache/MofuRun/imports/v1`）。
  macOS は `~/Library/Caches/MofuRun/imports/v1`、Windows は `%LOCALAPPDATA%\MofuRun\imports\v1`。
- YAML の解析結果、展開前の Prefab、AnimationClip の変換結果は Unilacrum が管理します。
  Unity 形式の YAML はキャッシュがない場合も UTF-8 のまま VYaml で読みます。対応範囲外の構文は YamlDotNet で再解析します。
  同じユーザーキャッシュの `Unilacrum/yaml/v1` に保存します。`ULAC_YAML_CACHE=0` でこの部分だけを無効化できます。
  FBX の保存済みオブジェクト ID 表と、対象プラットフォームごとの TextureImporter 設定もここに保存します。
  どちらも `.meta` の内容が変わると再解析します。画像キャッシュがヒットしたときは、書き込みや
  変更可能な配列の取得まで、シーンと Texture2D で画素を共有します。
  キーとパスは読み込み時に割り当て、マテリアル参照も毎回解決します。スクリプトの解決結果や
  加算参照ポーズの参照先に変更があれば解析済み YAML から再変換します。重み付き曲線とイベントなどのエディター用フィールドも保持します。
- 常駐プロセス（`--service`）では画像の RGBA と展開前の FBX・OBJ をメモリでも再利用します。
  画素は書き込み時に複製し、モデルは毎回独立したコピーから処理します。原本の内容と設定の照合は毎回行います。
  `MFR_IMPORT_MEMORY_MB` で保持量の目安を MiB 単位で指定できます。既定は 512 で、0 ならメモリ再利用だけを無効にします。
  画素のバイト数とモデルのシリアライズサイズの合計で計算し、古いものから破棄します。実際のメモリ使用量はこの値を超えることがあります。
  Core API では複数のビルドに同じ `AvatarImportCache` を `AvatarBuildOptions.Imports` で渡すと有効になります。
- `MFR_IMPORT_CACHE=0` で上記の YAML を含めてインポートキャッシュの読み書きを無効化できます。自動削除は行いません。
  ビルド停止中にキャッシュを削除すれば次回生成されます。破損や書き込み不可の場合は原本を使います。
- `MFR_IMPORT_WORKERS` は 1〜64、ビルド時の既定は利用可能な CPU 数と 8 の小さい方です。
  1 で逐次実行できます。リサイズと各ミップの行を分割し、同じマテリアルの独立した画像や
  同じプレハブから直接参照する FBX・Prefab はメモリ使用量を考慮して最大 4 件ずつ処理します。
  アニメーション関連の YAML は参照をたどりながら独立したファイルを最大 8 件ずつ先読みします。
  シーンへの登録、TTT のインポーター実行と NDMF のパスは元の順序を維持します。
  TTCE の描画処理にはこの並列数を使いません。

### ビルド中のジョブ

`MFR_JOB_WORKERS` でプロセスごとのジョブ並列数を 1〜64 に設定できます。
既定は利用可能な CPU 数と 8 の小さい方です。1 で同期実行します。
AAO の BlendShape 解析などは独立したジョブを並列実行し、大きな配列はバッチ境界で分割します。
短いループは依存先が完了していればその場で処理し、Transform の操作は呼び出し元で行います。

### Server GC と ReadyToRun を試す

Linux x64 で通常の Release ビルドと比較する場合は、MofuRun のルートから次のように実行します。
Server GC はプロセス単位で有効にできます。ここではヒープ数の上限を 4 にしています。

```sh
DOTNET_gcServer=1 DOTNET_GCHeapCount=4 ./src/cli/bin/Release/net11.0/MofuRun avatar.ulac built.ulac --project ./Project
```

ReadyToRun は実行前に一部のメソッドをネイティブコードに変換します。
通常のビルドと中間生成物を分け、実行先と同じ CPU・OS 向けに発行します。
初回はランタイム用パッケージの取得が必要です。

```sh
dotnet publish src/cli/MofuRun.csproj -c Release -r linux-x64 --no-self-contained \
  -p:PublishReadyToRun=true --artifacts-path "$PWD/obj/ready" -o "$PWD/bin/ready"
./bin/ready/MofuRun avatar.ulac ready.ulac --project ./Project
```

両方を試す場合は、発行した実行ファイルにも同じ環境変数を指定します。
インポーターの依存ライブラリやキャッシュバージョンが変わると再生成されるため、同じ入力で各構成を一度実行してから計測してください。
Server GC はピークメモリが増える場合があります。ReadyToRun は発行時間とディスク使用量が増えます。

### Android / iOS 向けにビルドする（実験版）

```sh
dotnet run -c Release --project src/cli -- Input.prefab android.ulac --project /path/to/project --build-target android
dotnet run -c Release --project src/cli -- Input.prefab android.vrca --project /path/to/project --avatar-check --build-target android
dotnet run -c Release --project src/cli -- Input.prefab check.vrca --project /path/to/project --avatar-check --build-target ios
```

`--build-target` は NDMF、画像のインポート、Unilacrum の出力先に反映されます。
ビルドサービスでも省略可能な `target` に `pc`（既定）、`android`、`ios` を指定できます。

Android の .vrca は `--local-test`、`--avatar-check`、`--avatar-build` で、次の 6 種を使ったメッシュに対応します。

- `VRChat/Mobile/Toon Standard`
- `VRChat/Mobile/Toon Lit`
- `VRChat/Mobile/Diffuse`
- `VRChat/Mobile/MatCap Lit`
- `VRChat/Mobile/Bumped Diffuse`
- `VRChat/Mobile/Standard Lite`

`--project` には `Packages/com.vrchat.base` と材質の参照先を含む Unity プロジェクトを指定してください。
フォールバック用の Mobile/Diffuse も必要です。未対応のシェーダーや参照の欠落があるとビルドを停止します。
モバイルの .ulac は材質参照を保持し、D3D11 シェーダーをコンパイルしません。

Android と iOS の両方で、単一ルートの Transform、Animator（Avatar 未設定）、
VRCAvatarDescriptor、PipelineManager の最小構成を .vrca にできます。匿名確認時は PipelineManager を補います。
iOS の `--avatar-check` と `--avatar-build` は `VRChat/Mobile/Toon Lit` と `VRChat/Mobile/Diffuse` のメッシュにも対応します。
プロジェクトの SDK ソースから Metal 用の ForwardBase を 1 Pass 生成します。
配布版には glslang、spirv-opt、spirv-cross を同梱します。
ソースから使う場合は `./fetch.sh` で [Unilacrum のサブモジュール](Unilacrum/native/metal/README.md) を取得してください。
初回の材質付き iOS ビルド時に自動でコンパイルします。手動で先に用意するには
`bash Unilacrum/native/metal/build.sh` を実行します。システムへのツールのインストールや PATH の設定は不要です。
Diffuse の `VRChat.cginc` とビルトインシェーダーのヘッダーも使います。
影と追加ライトは未対応で、実機表示と SDK 版との描画一致は未検証です。
iOS の Local Test は未対応です。簡易シェーダー、Surface Shader は PC のみ対応します。
Unity 連携からの送信は対象外です。[SDK 出力の比較と残る作業](docs/mobile-bundles.md)も参照してください。

#### Android の Local Test

Humanoid を使い、出力ファイル名の末尾を **`.android.vrca`** にしてください。
[VRChat の Android テスト手順](https://creators.vrchat.com/platforms/android/build-test-mobile/)に沿って
USB デバッグを有効にし、端末で VRChat を起動してワールドに入ります。Google Play 版での例です。

```sh
dotnet run -c Release --project src/cli -- Input.prefab Preview.android.vrca --project /path/to/project --local-test --build-target android
adb push Preview.android.vrca /sdcard/Android/data/com.vrchat.mobile.playstore/files/Avatars/
```

Avatars の SDK Test Avatars で Preview を選びます。転送先でも `.android.vrca` を維持します。
端末で確認した例では転送だけで一覧が更新されました。CLI は ADB を実行しません。
`--local-test` では元の PipelineManager を外し、バンドル生成時に一時 ID と VRCTestMarker を付けます。
SDK のリグやパフォーマンスの検証は行いません。

### PC アバターのパッケージをオフラインで確認する

`--avatar-check` は最適化後にコンポーネントとシェーダーを変換し、
PipelineManager の Blueprint ID を空にして Local Test マーカーの付かないバンドルを作ります。
PC 用の Humanoid と `--project`、次節と同じコンパイラ環境が必要です。

```sh
./with-lavapipe.sh src/cli/bin/Release/net11.0/MofuRun Input.prefab check.vrca --project /path/to/project --avatar-check
```

- 通常は一時的なコンテナ ID を自動生成します。手元の検証プロセスと照合するときは、
  あらかじめ新しく生成した `avtr_<小文字の UUID>` を環境変数 `ULAC_CHECK_CONTAINER_ID` で指定できます。
  これはバンドル名用の識別子です。素材、名前、その他の個人情報が匿名化されるわけではありません。
- `--avatar-check --preview-shaders` は Local Test と同じ描画の簡略化と、
  非対応スクリプトなどの警告付き除外を許可します。外観や SDK の検査結果は別途確認してください。
- 既に割り当てられたアバターの確認には、環境変数 `ULAC_AVATAR_ID` に同じ ID を指定し、
  `--avatar-build` を使います。PipelineManager の ID が異なる場合、未設定の場合、
  および `--preview-shaders` の併用時は失敗します。入力の ID を自動的に宛先には使いません。
- 信頼できるプロジェクトに限り、`--avatar-build --surface-shaders` または
  `--avatar-check --surface-shaders` で対応する独自の Pass、Surface Shader、
  組み込み Standard と Particles/Standard Unlit のコンパイルを有効にできます。
  この指定だけでは簡易 Unlit への置き換えや未対応スクリプトの除外を許可しません。
  参照先が存在してもインポートできない画像や、非対応のシェーダーがあると失敗します。
  `--project` の Assets・Packages で GUID が見つからない Texture2D は、
  Unity の削除済み参照と同じく null として書き出し、スロット数を報告します。
  必要なパッケージと画像を含む完全なプロジェクトを指定してください。
  生成した GPU コードは表示時に実行されます。配布に必要な利用許諾とクレジットも確認してください。
- どちらも出力先を `.ulac` にすると Writer に渡す前のデータを保存できます。
  `.vrca` の場合は Unilacrum がブロック圧縮、LZMA 圧縮と容量の検査を行います。
  同名の出力やライセンスファイルは上書きしません。

PC の `--avatar-build` と `--avatar-check` は、NDMF の処理後に通常の lilToon を自動で最適化します。
Multi、Lite、FakeShadow、モバイル向け出力と Local Test は対象外です。

1. lilToon の `lilToonSetting` で全材質とアニメーションの使用機能を集計します。
   アニメーションで切り替える材質や、特定の材質だけで有効な機能も含めます。
2. 同梱の lilToon 2.4.1 のテンプレートと `lilShaderContainer` を使い、材質と
   `UsePass` 参照先のシェーダーをメモリ上で再生成します。未使用機能の定義を省き、
   `lilToon: regenerated` にコンテナ数と再生成前後の `LIL_FEATURE_*` 定義名の種類数を出します。
3. `lilOptimizer.GetOptimizedText` に対象の全材質に同じ型と属性で保存された値を渡し、
   共通の値を定数化します。アニメーションで変わる値は変数として残します。
   `lilToon: optimized` に対象の材質数と定数定義数が出ます。

設定と入力ヘッダーの変更はビルド用の一時ディレクトリに限定します。
プロジェクトのシェーダーや設定ファイルは変更しません。再生成対象の
`_lilToonVersion` の既定値が 45 と異なる場合や、対応するテンプレートがない場合、
入力ヘッダーが非対応の場合はビルドを停止します。

CLI は SDK のビルド済みフラグを新たに設定しません。SDK の公開条件の検査、
アップロードやクライアントの起動も行いません。
Linux の Unity Editor から生成物を VRChat SDK の公開 API で送信する手順は
[Unity Integration](unityeditor-integration/README.md) を参照してください。

### VRChat の Local Test で確認する

以下は PC 向けです。Android は [Android の Local Test](#android-の-local-test) を参照してください。

Windows 向けアバターの D3D11 シェーダーは Linux 上で直接コンパイルします。Wine、MinGW クロスコンパイラ、Windows 版 D3DCompiler DLL は不要です。lilToon は `Assets` または `Packages` 以下の任意の場所に配置できます。マテリアルが参照するシェーダーの場所からヘッダーとライセンス文書を読み込むため、パッケージ内のディレクトリ構成は維持してください。

入力のシンボリックリンクはプロジェクト外のリンク先も読み込みます。信頼できる入力を使い、アセットと対応する `.meta` をプロジェクト内で隣り合わせに配置してください。親ディレクトリへ戻る循環はスキップします。同じ GUID が複数のパスに現れる場合は重複エラーになります。

[build-vkd3d.sh](build-vkd3d.sh) は `Unilacrum/native/vkd3d` の固定コミットを使い、`SV_InstanceID` 修正済みの Linux 実行ファイルを `obj/vkd3d/<コミット>/mofurun-shader` に生成します。`./build-unity-integration.sh` はこれをパッケージに同梱します。リポジトリ内の CLI はシェーダーが必要になったときに自動ビルドします。通常の `.ulac` 変換には不要です。

ビルドには Autoconf、Automake、Libtool、GNU Make、Flex、Bison、Perl の JSON モジュール、Vulkan のローダーとヘッダー、SPIR-V ヘッダー、`flock`、`tar`、`sha256sum` を使います。IDL ヘッダー生成用の `widl` がない場合は mingw-w64 v13.0.0 のソースアーカイブを取得して SHA-256 を検証し、Linux 用の `widl` だけを一時ビルドします。

vkd3d 用の追加パッケージをまとめてインストールする例です。

```sh
# Arch Linux
sudo pacman -S --needed base-devel perl-json vulkan-headers vulkan-icd-loader spirv-headers

# Debian / Ubuntu
sudo apt-get install build-essential pkg-config autoconf automake libtool flex bison libjson-perl libvulkan-dev spirv-headers
```

CLI のビルトインシェーダーは `unityeditor-integration/BuiltinShaders~` を使用します。別のヘッダーを使う場合は `ULAC_BUILTIN_SHADERS` に `Shaders/CGIncludes` と `license.txt` の親ディレクトリを指定します。

```sh
./write-local-test.sh ./Project ./Project/Assets/Avatar.prefab ./Preview.vrca
# 次回から同じファイルを更新する
./write-local-test.sh --replace ./Project ./Project/Assets/Avatar.prefab ./Preview.vrca
```

スクリプトは Lavapipe を選択し、MofuRun の `--project` と `--local-test` を使います。出力が `.vrca` の場合はビルド後の `SceneDocument` を同一プロセス内の Unilacrum Writer に直接渡します。中間ファイルが必要な場合は CLI で出力に `.ulac` を指定してください。入力には `.ulac` も使えます。必要なら出力名の後に `--trace-and-optimize` などを付けます。VRChat の Local Test から参照できる場所に `.vrca` と付属の `.vrca.licenses.txt` を一緒に置いてください。アップロードやクライアントの起動は行いません。

既定では新規作成のみです。`--replace` は既存の通常ファイル 2 点を指定したときだけ使えます。ファイルをシンボリックリンクで公開している場合は、リンク先の実体を指定してください。ビルドとバンドル作成が成功した後に同じファイル名で差し替えるため、ビルド失敗時も前の版を使えます。

このモードには Humanoid のリグ、Avatar Descriptor、対応するマテリアルが必要です。NDMF 処理後のテクスチャを使って D3D11 シェーダーをコンパイルします。`--local-test` は PC 向けの VRChat 用コンポーネント変換を有効にし、PipelineManager を取り除きます。未対応の MonoBehaviour は最適化まで保持し、最後の変換で件数を警告して除外します。通常の出力では保持し、`--project-components` のみを指定した場合は変換に失敗します。

MofuRun は未コンパイルのシェーダーを既定で最大 8 並列で処理します。
`ULAC_SHADER_WORKERS`（1〜64）で並列度を指定できます。
Linux では `$XDG_CACHE_HOME/MofuRun/d3d11/v1`（既定は `~/.cache/MofuRun/d3d11/v1`）に
コンパイラ本体、共有ヘッダー、各ジョブのソースに対応する DXBC とリフレクション結果を保存します。`ULAC_SHADER_CACHE=0` でキャッシュを無効にできます。
lilToon がビルド時に書き換える `lil_common_input_opt.hlsl` は、コンパイラが全ステージで未使用と確認したジョブに限り、内容が変わってもキャッシュを再利用します。
読み込んだジョブはヘッダーの内容ごとに保存します。`.shader` の書き換えで生成する HLSL 自体が変わった場合は別のジョブとして扱います。
Local Test は既定で非圧縮の UnityFS を出力します（`ULAC_LOCAL_LZMA=none`）。圧縮時間を省けますが、出力サイズは大きくなります。
PC の非圧縮 Local Test では、メッシュ、アニメーションクリップ、シェーダーの書き出しを最大 6 並列で処理します。
全テクスチャを RGBA8 のまま出力できる場合は、画素をシーンから出力先に直接書き込みます。
LZMA 圧縮を使うには `ULAC_LOCAL_LZMA=fast` を指定します。7-Zip を使う場合は `compact` で圧縮率を優先し、`classic` で従来設定に戻せます。

テクスチャの圧縮は UnityFS の圧縮と別に選択できます。既定は `ULAC_LOCAL_TEXTURES=rgba` です。
`ULAC_LOCAL_TEXTURES=bc` で Unilacrum の PC 向けブロック圧縮を使用します。
結果のキャッシュを無効にする場合は `ULAC_TEXTURE_CACHE=0` を指定します。

Local Test のシェーダーは既定で圧縮探索を省き、LZ4 のリテラルだけで格納します（`ULAC_LOCAL_SHADER=literal`）。
`ULAC_LOCAL_SHADER=cache` で LZ4HC 圧縮結果を `Unilacrum/shader-lz4` にキャッシュし、`classic` で毎回圧縮します。
この指定は UnityFS の圧縮設定と独立しています。

Local Test での描画には次の制約があります。近似や代替を使った場合は標準エラーに件数を出します。

- lilToon も他のプロジェクトシェーダーと同じ ShaderLab コンパイラで処理します。パスの種類と順序はソースから読み取ります。`--no-surface-shaders` でも lilToon パッケージの処理は有効です。
- D3D11 では、`#pragma hull` と `#pragma domain` を対で指定したパスをテッセレーション付きで出力します。lilToon の Tessellation も同じ経路で処理します。
- lilToon Multi はマテリアルに保存されたローカルキーワードをパスごとに選んでコンパイルします。第1発光の `_EMISSION` は宣言されたパスで実行時に切り替えられるように両方のプログラムを生成します。Gem と Refraction は GrabPass と各描画パスを定義順に出力します。Fur は表面と影に加えて、毛束用のジオメトリシェーダーも必要です。同梱の vkd3d では、ステレオ描画用の `SV_InstanceID` をジオメトリシェーダー経由で渡せます。
- Local Test では、SDK の Mobile/Standard Lite を組み込みの Standard 相当の照明で、Mobile の加算パーティクルを頂点色と主テクスチャの加算合成で表示します。元のシェーダーとは見え方が異なる場合があります。通常の Standard マテリアルにも対応します。これらには lilToon のインストールや `--preview-shaders` は不要です。
- 組み込みの `Particles/Standard Unlit` に BRP のシェーダーヘッダーを使い、保存済みキーワードに応じて透過、発光、色合成、カメラフェード、フリップブックを処理します。ソフトパーティクルの深度フェードと歪みは未対応です。歪みを使う場合やパーティクル専用の独自シェーダーをコンパイルしない場合は、主テクスチャや色を使う簡易的な Unlit 表示になります。無効かつグリッド方式に設定されたテクスチャシートでは、使用されない Sprite 参照を省きます。
- メッシュに未対応のシェーダーが混在する場合は、`write-local-test.sh` の出力名の後に `--preview-shaders` を指定すると簡易表示にできます。CLI では `--local-test` と併用します。主テクスチャ、色、UV、透過・カットアウト設定などを使い、照明や独自の効果を省きます。この指定だけではプロジェクト独自のシェーダーをコンパイルしません。
- Local Test は既定でプロジェクトの Surface Shader や頂点・フラグメントプログラムをコンパイルします。生成した GPU プログラムはアバターの表示時に実行されるため、信頼できるプロジェクトで使用してください。`--no-surface-shaders` で汎用コンパイルを無効にできます。`--avatar-check` と `--avatar-build` では引き続き `--surface-shaders` を明示してください。出力に必要な利用許諾とクレジットは入力ごとに確認してください。
- Surface Shader は組み込みレンダーパイプラインの ForwardBase に対応します。`SurfaceOutput` と `LightingUnlit` を使う単一の Surface プログラム、または法線を書き換えない `SurfaceOutputStandard` のプログラムで、UV、ワールド座標、頂点色、2D テクスチャ、頂点変更、発光と透過を扱います。画面座標、ワールド法線（Standard）、単一の GrabPass にも対応します。Standard は距離減衰、頂点ライト、環境光、影、ForwardAdd に対応し、`addshadow` の指定で頂点変更を反映する ShadowCaster も生成します。独自のクリップ処理を伴う影は未対応です。
- 明示的な `Pass` では先頭の SubShader が組み込みレンダーパイプライン向けの場合、`CGPROGRAM` / `HLSLPROGRAM` の頂点・フラグメント処理を使います。Always、ForwardBase、ForwardAdd、ShadowCaster、GrabPass の記述順を保持し、共有コード、ステンシル、ColorMask、ブレンド、深度設定を読み取ります。ForwardAdd は平行光源、点光源、スポットライト、平行・点光源の Cookie に対応します。追加光源の影はパスの宣言に従います。
- 独自の Pass と Surface では、照明とステレオを除いて各パス最大4通りまで `shader_feature` と `multi_compile` を展開します。収まらないグループは保存済みの設定に固定します。必ず1つ選ぶグループに保存値がなければ先頭のキーワードを使います。`dynamic_branch` の真偽値は保存済みキーワードで固定し、実行中の切り替えには対応しません。明示的な ShadowCaster で深度とキューブの両方を除外する指定があればそのパスを省きます。霧への対応は限定的です。
- `--preview-shaders` では既定マテリアルなどの Standard 表現に BRP の ForwardBase、ForwardAdd、ShadowCaster を使います。主テクスチャ、色、滑らかさ、法線、発光、透過に対応します。任意の Standard マテリアルの全機能には対応していません。
- プロジェクトのシェーダーではカメラと共有する `.renderTexture` の参照も保持します。明示的なパスでは描画設定のない `Category`、タグ付き GrabPass に対応し、エディター用の選択パスは省きます。パーティクルの手続き的な GPU インスタンシングは使いません。
- 組み込みヘッダーに加えて同じディレクトリとその配下の `.cginc` と `.hlsl` を展開できます。`#include "./CG/Lighting.cginc"` のように書き、入れ子の参照は各ヘッダーの位置から解決します。絶対パス、親ディレクトリへの移動、リンク、循環参照は対象外です。明示的なパスのジオメトリシェーダーには `#pragma geometry` を使えます。エントリー名を `geom` に置き換える際、同名の識別子が既にあるパスは対象外です。`UsePass` は同じディレクトリにある `.shader` の先頭の SubShader に直接宣言されたパスを、シェーダー名とパス名が一意な場合に取り込みます。ベイク用の `/META` は省きます。パス構成などをインポートできない場合は簡易表示に戻ります。単体ビルドでは、対応対象と判定したプログラムのコンパイルに失敗するとビルドを中断します。
- 削除済みの Texture2D はシェーダーの既定値を使います。解決できた他のスロットは TTT の処理対象です。
- プロジェクト画像は `.meta` の `TextureImporter.textureShape: 2`（Cube）を確認してから Cubemap として取り込みます。画像の寸法だけで Texture2D を Cubemap に変換することはありません。
- Cube の配置は `generateCubemap` に従います。自動判定（6）は横十字（4:3）、縦十字（3:4）、横一列（6:1）、縦一列（1:6）、緯度経度パノラマ（2:1）、球面マップ（1:1）に対応します。明示指定では 6 面配置（5）、緯度経度（2）、球面（1、旧設定の 3 と 4）を使えます。
- Radiance RGBE（`.hdr`）は幅が高さの2倍から1ピクセルずれていても受け付け、面のサイズを2の累乗に揃えます。
- OpenEXR（`.exr` および中身が OpenEXR の `.hdr`）は配布物に含めた OpenEXR 3.5.5 で読みます。システムの OpenEXR は使用しません。原点がずれたデータウィンドウやタイル画像にも対応します。単一のカラー画像を対象とし、Deep EXR や複数レイヤーの合成には対応しません。
- `dotnet build` だけで同梱ライブラリを作っていない場合とメモリ上の画像には、純 C# の TinyEXR.NET を使用します。この経路では DWAA / DWAB の圧縮データ、LJ2K、Zstd などは読めません。公式版を使用するには、先に `./build-openexr.sh` を実行してください。
- EXR の HALF は RGBAHalf、FLOAT を含む画像と Radiance RGBE は RGBAFloat でデコードします。Cubemap では投影前の画像を保持し、Unilacrum が面ごとに圧縮します。
- 各面のサイズ上限とミップ設定を反映します。反射用の畳み込み、面境界の補正、NDMF 内での Cubemap の編集には対応していません。

MA がメッシュの一部を隠すために生成した 3 軸すべてが NaN の定数スケールと、初期状態を保つ単一ソースの VRCScaleConstraint の重みは、そのまま書き出します。

### Local Test の一括検証と計測

Linux で Release CLI と上記の Local Test の依存関係を用意します。一括検証は CLI の `--batch-local-test` から実行できます。出力にはプロジェクト外のディレクトリを指定します。**同じ出力先で再開し、新しい出力先で全件を実行します。**

```sh
mfr=./src/cli/bin/Release/net11.0/MofuRun
# UnityProject/proj1、UnityProject/proj2、… の全候補を順番に検証
"$mfr" --batch-local-test ~/UnityProject ../LocalTest/run-01
# 既存の配置先を明示する場合
"$mfr" --batch-local-test ~/UnityProject ../LocalTest/run-02 --avatars ../LocalTest/Avatars
# 配置せずベンチマークだけを行う場合
"$mfr" --batch-local-test ~/UnityProject ../LocalTest/run-03 --no-install
# 探索だけを行う場合
"$mfr" --batch-local-test ~/UnityProject ../LocalTest/scan-01 --scan-only
# 小物も展開して従来と同じ範囲を検証し、同時処理を 4 ファイルに制限
"$mfr" --batch-local-test ~/UnityProject ../LocalTest/scan-02 --scan-only --full-scan --scan-workers 4
```

同じ出力先で再開すると、探索が完了し、アセット・ビルド・配置に失敗がなかったプロジェクトは探索ごとスキップします。プロジェクトの絶対パスで照合するため、追加した別のプロジェクトは探索します。`--scan-only` は常に探索します。`--full-scan` または `--include-sdk-avatars` の設定を変えた場合も再探索します。これらの設定を記録していない旧ログは通常の探索として扱います。

未完了のプロジェクトは再探索し、`private/results.jsonl` の入力ファイルの絶対パスとアバターのルート ID で前回の結果を照合します。成功済みはスキップし、失敗・時間切れ・未実行・新規追加の候補をビルドします。途中停止で `summary.json` がない場合も再開できます。配置が必要な場合は同じ配置先への成功記録が必要です。`--keep-bundles` ではバンドルとライセンスが残っている場合だけスキップします。完了済みプロジェクト内の新規アバター、入力内容やビルドオプションの変更は検出しません。変更後の再検証や全件の速度比較には別の空の出力先を指定してください。

`public/` と `private/` の `results.jsonl` は追記形式です。2 回目以降はケース番号とログ名に `R0002-` などの接頭辞を付けます。プロジェクト単位のスキップは `kind: project_skip` と `previous_project`、個別スキップは `previous_case` で記録します。`skipped_projects` は省略したプロジェクト数、`skipped` はその中の候補も含むスキップ件数です。`public/summary.json` は今回の集計で、`skipped` をビルド件数・成功件数・ビルド時間から除外します。前回の集計は再開時に `public/summary-before-R0002.json` などへ移します。

一括実行は `ULAC_LOCAL_LZMA=fast` で圧縮し、成功した全候補をライセンスファイル付きで VRChat の Local Test に配置します。単体ビルドの圧縮設定は変わりません。`--avatars`、環境変数 `MOFURUN_AVATARS`（絶対パス）、WINEPREFIX、Steam の Proton 環境（通常版と Flatpak）の順で配置先を選びます。既存の Avatars ディレクトリが必要です。リンク切れや存在しない配置先は開始前にエラーになります。`--no-install` と `--scan-only` では配置先を確認しません。

ファイル名には `MFR-`、ケース番号、アバター名を使い、同名ファイルがある場合は連番を付けます。既存のアバターは上書きしません。再実行で古い版が残ります。配置だけが失敗した場合は `private/` に成果物を残し、次の候補に進みます。`summary.json` の `installed`、`install_failed`、`install_ms` は配置件数、配置失敗数、配置時間です。ビルド時間には配置時間を含めません。実際の配置先や失敗理由は `private/results.jsonl` に記録します。

既定の `--vulkan gpu` はシステムの Vulkan 設定を引き継ぎ、TTCE-Wgpu で専用 GPU を優先します。対象が見つからない場合、TTCE-Wgpu は利用可能なアダプターを選び直します。特定のドライバーを使う場合は `VK_DRIVER_FILES` と `VK_ICD_FILENAMES` に同じ ICD JSON の絶対パスを指定できます。CPU での比較には `--vulkan lavapipe` を指定してください。こちらは Lavapipe の設定ファイルが見つからなければ探索前に終了します。`--scan-only` はこの確認を省略します。

`summary.json` の `vulkan` は要求した設定です。実際の選択は `results.jsonl` の `adapter.device`（`DiscreteGpu`、`IntegratedGpu`、`Cpu` など）と `adapter.backend`（`Vulkan` など）で確認します。デバイス名は非公開ログに残します。選択ログがない場合は `adapter` が `null` になります。ビルド開始時に Vulkan デバイスが見つからない場合は `vulkan_unavailable`、TTCE-Wgpu が不足する場合は `ttce_unavailable` と記録します。

プロジェクトの探索と GUID 索引では、プロジェクト内で見える名前を使って[Unity の除外規則](https://docs.unity3d.com/6000.0/Documentation/Manual/SpecialFolders.html)を適用します。`.` で始まる名前、`~` で終わる名前（`UnitTests~`、`Samples~` など）、`CVS`、拡張子が `.tmp` のファイルを除きます。例えば `Assets/Shared` が外部の `.hidden` を指す場合は読み込み、`Assets/Shared~` なら読み込みません。`--full-scan` も同じ範囲です。

`Packages/manifest.json` があるプロジェクトでは、`Packages` 直下のディレクトリのうち `package.json` があるものを探索します。マニフェストを省いた部分的なプロジェクトでは従来どおり `Packages` 以下も探索します。`--assets` で直接指定したフォルダーにはこれらの除外規則を適用しません。

既定では VRChat SDK 同梱の Robot Avatar などを除くため、`Packages/com.vrchat.avatars/`、`Packages/com.vrchat.base/`、`Assets/VRCSDK/` のファイルを探索対象から外します。これらを参照するユーザーの Prefab Variant やシーンは引き続き対象です。SDK 同梱のアバターも検証する場合は `--include-sdk-avatars` を指定します。`--scan-only` でも同じ設定が適用されます。

入力直下の `Assets` を持つ各プロジェクト、または指定した単一プロジェクトの `Assets` と `Packages` 以下で、シンボリックリンクをたどって `.prefab` と `.unity` を探索します。Prefab Variant とネストを展開し、同一 GameObject 上の VRCAvatarDescriptor と PipelineManager で判定します。非アクティブ、同名、同じ Blueprint ID、同一 Prefab の複数のインスタンスも個別に数えます。シーンでは照明や NavMesh などのシーン設定を除き、該当オブジェクトと子孫を切り出すため、外部オブジェクトへの参照は解決できないことがあります。ファイル全体の展開に失敗した場合は探索エラーとなり、その中の候補数は未確定です。

通常の探索では、FBX・OBJ を直接参照する標準的な小物 Prefab を YAML の全文解析前に判別します。判別できない場合は YAML のコンポーネントと追加・上書き、参照先の Prefab を調べ、アバター候補がないと判定できる小物の FBX・OBJ 展開を省きます。これらも `inventory.jsonl` に候補ゼロの行を残すため、通常探索と全件探索でファイル順とケース番号は同じです。省いたモデルのメッシュや Override の不具合まで検証する場合は `--full-scan` を指定します。SDK サンプルの指定は独立しています。

通常の探索と Local Test では、参照元の Prefab がないインスタンス、対象が消えた Override や削除指定、所有先のないコンポーネントなどを警告付きで省きます。親が消えた追加オブジェクトはルートに残します。音声、サブメニュー、メニュー画像などの任意参照も、プロジェクト内に該当するアセットがなければ警告して空にします。Local Test では、元の FBX から消えた骨格の枝に人体の割り当てがなく、残りの骨を照合できる場合に限り、その枝を省きます。ルートに Animator が複数ありコントローラーが異なる場合、Local Test では警告して先頭の Animator を使います。異なるリグの競合はエラーになります。加算アニメーションの参照ポーズがプロジェクトから消えている場合は、警告を出して参照ポーズを外し、元のカーブを残します。アニメーションの NaN の傾きは 0、非有限のウェイトは 1/3 に置き換えます。ステップ補間を表す無限大の傾きは保持します。結果に欠落や差異があり得るため、成功時にもログを確認してください。

`--full-scan` の探索と通常のアバター書き出しでは、これらの緩和を適用しません。従来どおり、参照元を特定できる削除済みプロパティの Override などは省きます。循環参照、壊れたファイルへのリンクや出力先の不備は引き続きエラーです。

探索の並列数は `--scan-workers N`（1〜64）、環境変数 `MFR_IMPORT_WORKERS`、利用可能な論理 CPU 数（上限 64）の順で決めます。YAML 読み込みからモデルのインポートと Prefab 展開までファイルごとに並列処理し、先に `Assets`、次に `Packages` をそれぞれ幅優先で探索し、同一ディレクトリ内は名前順に処理結果を出力します。従来のパス順とケース番号が異なる場合があります。大きなモデルが多くメモリが足りない場合は並列数を下げてください。1 で逐次実行できます。候補が届くと残りの探索と並行して依存関係の読み込みとビルドを開始します。ビルドは一度に 1 件です。探索結果の集計行はそのプロジェクトの候補処理後に出力します。`scan_ms` と `build_ms` は重複するため、全体の所要時間には `elapsed_ms` を使います。`summary.json` に `scan_workers` と `full_scan` を記録します。

プロジェクト内の GUID 索引とインポート済みのモデル階層を共有し、各ワーカーは展開した親 Prefab を複製して Variant の変更を適用します。FBX のジオメトリはファイルごとに解放します。探索中はプロジェクトのファイルを変更しないでください。

祖先の Prefab を指す削除指定は、Variant のルートをたどり、元の種類とファイル ID を確認して各階層の ID に変換します。親の Prefab ですでに消えた GameObject やコンポーネントに対する削除指定は、参照先の GUID が一致すれば警告を出してスキップします。追加コンポーネントの `m_AddedComponents` に対応する項目がない場合は、同じインスタンスの `m_GameObject` と `m_CorrespondingSourceObject` から所有先を確認して末尾に追加します。所有先を特定できない場合はエラーにします。

各ビルドは別プロセスで実行します。成功条件は Local Test が正常終了し、空でない `.vrca` とライセンスファイルを生成することです。VRChat での表示や動作は未検証です。`--keep-bundles` で非公開側にも成果物を残せます。`--trace-and-optimize` も指定できます。タイムアウトはプロジェクトの探索ごと、ビルドの試行ごとに `--timeout 1800` 秒です。途中で失敗しても次へ進み、探索エラー、ビルド失敗、配置失敗、候補ゼロのいずれかがあれば終了コード 1 を返します。

一括検証では、既定で `--surface-shaders` が有効です。信頼できるプロジェクトを指定してください。対応する独自シェーダーをコンパイルし、未対応のものには簡易表示を使います。簡易表示では独自の効果や照明を再現できない場合があります。次のオプションはどれか1つを指定できます。

- `--no-surface-shaders` は汎用コンパイルを省き、未対応シェーダーで停止した場合に簡易表示で一度再試行します。
- `--preview-shaders` は汎用コンパイルを省き、最初から簡易表示を許可します。
- `--strict-shaders` は汎用コンパイルと簡易表示への自動再試行を無効にします。

同じ出力先に既定の設定で再実行すると、以前プレビューを許可して成功したケースのうち、独自シェーダーをまだ試していないものを再検証します。通常設定で簡易表示なしに成功したケースは引き続き省きます。ネイティブコンパイラがシェーダーのジョブに失敗した場合は、そのアバター全体を独自シェーダーのコンパイルなしで一度だけ再試行します。

- `preview_shaders` は簡易表示の許可、`surface_shaders` は独自シェーダーのコンパイル指定です。成功時の `preview_materials` と `authored_materials` はそれぞれ簡易表示と独自シェーダーを使ったマテリアル数です。`preview_shader_guids` に簡易表示の対象を重複なしで記録します。GUID 不明の場合は `unknown` です。集計の `with_preview_materials` と `with_authored_materials` はそれぞれに該当する今回の成功件数で、両方に該当する場合があります。
- `invalid_shader_jobs` は、プレビューを許可した Local Test で vkd3d の `E5010: Invalid lvalue` により除外したコンパイルジョブ数です。成功したバリアントを残し、全バリアントが失敗したパスはプログラム数ゼロで出力します。該当パスの描画効果は失われます。詳細は診断ログに記録します。
- `shader_retries` は再試行数、`recovered_with_preview` は再試行で成功した件数です。各候補の結果と `ms` は最終試行を示し、再試行した場合は `strict_attempt` または `surface_attempt` に初回のエラー、時間、ログの場所を残します。`build_ms` は全試行の合計です。
- Local Test で Animator Controller の GUID がプロジェクトのメタデータに存在しない場合、最適化後の出力で参照を空にし、警告と `missing_controllers` に件数を残します。対応していない形式でも GUID の所在が分かる場合は失敗として扱います。
- **共有用の `public/`** に集計の `summary.json`、工程別の時間と結果を記録した `results.jsonl`、詳細な `logs/` を出力します。`results.jsonl` の `diagnostic_log` から、プロジェクトごとの探索ログ、展開に失敗したファイルの例外、成功・失敗を含む各ビルドのログを開けます。NDMF の警告、処理ログ、例外、スタックトレースのソースファイル名と行番号を残します。
- **共有前に内容を確認してください。** 絶対パスと VRChat の識別 ID（`usr_`、`avtr_`、`wrld_` など）はパターンでマスクし、アダプターの詳細行を除きます。アバター名、オブジェクト名、相対パス、アセット GUID などはログに残ります。ツールが出す自由形式のメッセージは完全には匿名化できません。集計だけを渡す場合は `summary.json` と `results.jsonl` を選んでください。
- **`private/` は共有しないでください。** `results.jsonl` で同じ `case` の入力パス、名前、再現コマンドを確認できます。プロジェクト別の `inventory.jsonl` は対象外を含む全ファイルと探索例外、`scan.log` は探索ログ、各 `.log` は警告と例外の詳細です。記録した単体ビルドのコマンドを再現する場合は出力と `--timings` に新しいパスを指定してください。

時間の単位はミリ秒です。`ms` はプロセス起動を含み、`stages_ms` は読み込みとバインド、NDMF、マテリアルとシェーダー、書き出しの順です。強制終了時は完了した工程のみ計測できます。探索や先行ビルドでキャッシュが温まります。比較時は同じビルド、フラグ、キャッシュ条件を使ってください。`MFR_IMPORT_CACHE=0 ULAC_SHADER_CACHE=0` で両キャッシュを無効にできます。レポートの分離と失敗後の継続は `dotnet run -c Release --project src/tests -- --batch-local-test` で検査できます。

### Trace and Optimize

ルートに AAO Trace and Optimize があればそのまま設定を使います。次のコマンドでは未設定のときだけ上流の既定値で追加します。

```sh
dotnet run --project src/cli -c Release --no-build -- avatar.ulac optimized.ulac \
  --assets ./Assets --trace-and-optimize
```

`--trace-settings FILE` はルートに Trace and Optimize がなければ追加し、JSON に書いた項目だけを上書きします。既存のコンポーネントの設定は省略した項目に残ります。編集用の全項目を取得するには `./src/cli/bin/Release/net11.0/MofuRun --print-trace-settings > trace.json` を実行します。全項目を読み込むと、元の設定もすべて置き換わります。

たとえば次の `trace.json` で PhysBone の最適化を止め、`Outfit/Hair` を除外します。

```json
{
  "optimizePhysBone": false,
  "debugOptions": {
    "exclusions": ["Outfit/Hair"]
  }
}
```

```sh
./src/cli/bin/Release/net11.0/MofuRun avatar.ulac optimized.ulac --assets ./Assets \
  --trace-settings trace.json --dump-aao > report.json
jq '.configuration' report.json
```

`exclusions` を指定するとリスト全体を置き換えます。パスはプレハブ展開直後のアバタールートからの相対パスです。同名の候補がある場合は文字列の代わりに `{"nodeId":"シーン内の ID"}` を指定できます。除外の効き方は AAO の各パスに従います。たとえば `noSweepComponents` は AAO の削除を止めますが、先に実行される MA の未参照オブジェクト削除は有効です。`--aao-settings` は別のオプションで、プロジェクト側の無視するスクリプトを指定します。

`--assets` は外部参照がある場合に、アセット本体と対応する `.meta` があるディレクトリを指定します。サブディレクトリも検索します。ファイル名だけで依存先を推定せず、GUID とファイル ID で解決します。プレハブの入れ子や FBX、メッシュ、マテリアル、画像、アニメーション、コントローラー、アバターマスク、表情メニューなどが対象です。DLL は参照しません。

プロジェクト全体を指定する場合は `--project DIRECTORY` を使います。`Assets` と、存在すれば `Packages` の下のメタデータを索引化します。`Library` やパッケージキャッシュは対象外です。外部パッケージのアセットを参照する場合は `Packages` に実体が必要です。`--assets` との併用はできません。

`--project` のときは入力にテキスト形式の `.prefab` も指定できます。Unilacrum の SceneDocument に読み込んでから通常のビルドを実行します。入力プロジェクトへのインポートや書き戻しは行いません。出力には新しいファイル名を指定してください。

```sh
./src/cli/bin/Release/net11.0/MofuRun ./Project/Assets/Avatar.prefab built.ulac --project ./Project
```

依存元が更新され、Prefab の上書き対象が原本から消えている場合があります。原本 GUID とルートへの上書きを確認できた場合に限り、消失した対象への数値等の変更、残存対象と重複する外部参照、既に消えた GameObject の削除指定を警告付きでスキップします。ScriptedImporter の階層、追加先、stripped の参照、固有のオブジェクト参照は厳密に照合します。

制約の参照先が Prefab や FBX の Transform の場合は、親まで含めて `AvatarConstraintSource.*` に保存します。アバター直下には複製されず、再ビルドでも同じ参照先を共有します。

AnimatorState や BlendTree の Motion は Unilacrum の `AvatarPlayback` が GUID、fileID、参照の `type` で解決します。単体の `.anim`（`type: 2`）と FBX 内のクリップ（`type: 3`）は、同じ fileID `7400000` を持つ場合があります。元のファイル形式は fileID だけでは特定できません。

`--project` で fileID が `7400000` のとき、次の 2 つの場合はビルド用のモーションを空にして警告します。`.ulac` の `MofuRun.MissingMotion.*` に理由、参照先の GUID と fileID、参照元ごとの ID と `type` を残します。

- `MissingAsset` は GUID に対応するアセットを解決できなかった場合です。`Assets` または `Packages` に依存ファイルと元の `.meta` があるか確認してください。
- `ReferenceTypeMismatch` は `type: 2` で FBX を参照した場合、または `type: 3` で `.anim` を参照した場合です。

AAO は未解決のコントローラーや参照型の不一致があると、アニメーション対象になり得るオブジェクトを広く保持します。
プレイヤー用の変換では、読み込み済みのコントローラーにある参照のうち、`Assets` と `Packages` の
`.meta` にも GUID がないクリップだけを空のモーションとして扱い、他のステートや依存関係を通常どおり解析します。
編集用の出力と既に欠損情報を含む入力は引き続き保護します。

入力を修正した後は原本から再ビルドしてください。`--assets` での欠落や型の不一致、存在するファイルの読み込み失敗、FBX 内のクリップ ID の解決失敗はエラーになります。

メッシュの `.asset` では、通常の頂点ウェイト、ボーン番号だけを記録した重み 1 の頂点、`m_VariableBoneCountWeights.m_Data` を読み取ります。可変長の表がある場合は、1 頂点あたり最大 255 本のウェイトを MA と AAO に渡します。`m_StreamData` で参照する頂点バッファーは `--assets` 内の `.resS` または `.resource` ファイルから読み込みます。相対パスをメッシュのディレクトリ、次にアセットルートから解決します。`archive:/` で始まる場合は接頭辞を除いた相対パスに展開済みのファイルが必要です。

Mesh、Avatar、Texture2D、Material は YAML に加え、型情報を含むリトルエンディアンの [SerializedFile v22](https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/SerializedFile.cs) を読み取ります。同じ形式の `.asset` に格納された編集用の BlendTree と AnimationClip も読み取れます。複数のオブジェクトがある場合は参照のファイル ID とクラス ID を照合します。[テスト](src/tests/SerializedAssetTests.cs) では Unilacrum が書き出したデータを使っています。マテリアルと画像を同じファイルに保存した場合のローカル参照にも対応します。外部参照では [UnityGuid の表記](https://github.com/AssetRipper/AssetRipper.Primitives/blob/master/AssetRipper.Primitives/UnityGuid.cs) に変換した GUID を照合します。型情報の省略されたファイルや AssetBundle 自体の入力には対応していません。

圧縮メッシュは `m_CompressedMesh` から位置、法線、接線、頂点色、UV、ウェイト、インデックスを展開します。[AssetStudio のメッシュ処理](https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/Classes/Mesh.cs) と [ビット列の形式](https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/Classes/AnimationClip.cs) を参照し、合成データで検証しています。

PNG、JPEG、TGA、BMP、Radiance RGBE、OpenEXR に加え、次の画像を通常のテクスチャとして読み込みます。チャンネルごとに 8 bit は RGBA32、16 bit 整数は RGBA64、半精度は RGBAHalf、単精度は RGBAFloat を使います。16 bit PNG にも対応します。

| 形式 | 読み込み範囲 |
| --- | --- |
| PSD / PSB | 保存された合成画像。非圧縮、RLE、ZIP、予測付き ZIP。RGB・グレースケールは 8 / 16 / 32 bit、ビットマップは 1 bit、インデックスは 8 bit。CMYK と Lab は ICC プロファイルを適用せず近似変換します。マルチチャンネルとダブルトーンは対象外です。 |
| TIFF（`.tif`、`.tiff`） | 最初のページ。RGB とグレースケールはストリップ・タイルに対応します。16 / 32 bit 浮動小数点の負値や 1 を超える値を保持します。64 bit 浮動小数点と 32 bit 整数は単精度に変換します。パレットなどは LibTiff.NET の 8 bit RGBA 変換に依存します。 |
| GIF | 最初のフレームを 1 枚の画像として使います。 |
| IFF | Amiga ILBM / PBM の非圧縮・ByteRun1（HAM は対象外）、Maya CIMG の RGB / RGBA 8 / 16 bit タイルと RLE。 |
| PICT（`.pict`、`.pic`、`.pct`） | QuickDraw.Pict で描画できる PICT。512 バイトのヘッダーがあるファイルとリソース形式を扱います。外部コーデックやフォントが必要な描画は未対応です。 |

TTT のレイヤーは [PSD インポーター](#ttt-の-psd-インポーター) で扱います。`.meta` にあるミップマップやフィルター、ストリーミングなどの設定を SceneTexture と `AvatarTexture.*` に格納します。ミップを生成するときは画素の重なり面積で重み付けし、[sRGB の色成分](https://www.w3.org/TR/css-color-4/#predefined-sRGB) を線形に変換してから平均します。

Texture2D の `.asset` は画像の向き、ミップマップ、サンプラー設定を保持します。非圧縮の [TextureFormat](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/TextureFormat.html) のうち対応する形式は [TexturePixels.cs](src/Compatibility/TexturePixels.cs) を参照してください。DXT1・3・5、BC4〜7、ASTC の LDR、ETC、ETC2、EAC、ATC、PVRTC は [AssetRipper.TextureDecoder](https://github.com/AssetRipper/AssetRipper.TextureDecoder/tree/2.6.3) で展開します。独立した圧縮ブロックでは、Trace and Optimize のアトラス化と Max Texture Size のミップ抽出で AAO がブロック単位のコピーを使えます。PVRTC は隣接ブロックにも依存するため、部分コピーの結果は未検証です。MA や AAO が作成したテクスチャの圧縮データを別の処理が要求すると、Unilacrum の DirectXTex と astcenc を利用できます。サブモジュールを使用する場合は .NET のビルド前に `bash Unilacrum/native/texture/build.sh` を実行します。BC6H、ASTC HDR およびネイティブライブラリがない環境では [BCnEncoder.Net](https://github.com/Nominom/BCnEncoder.NET) または [AstcSharp](https://github.com/Erik-White/AstcSharp/tree/v3.1.0) で各ミップを個別にエンコードします。ASTC HDR の 6 形式は AstcSharp で展開します。Crunch は未対応です。

対応する Texture2D の元データはミップ単位の配置を保って `LoadRawTextureData`、`GetRawTextureData<T>`、`GetPixelData<T>`、`SetPixelData<T>` から読み書きできます。`.ulac` では SceneTexture に RGBA8 のプレビューを残し、他の形式のバイト列は `AvatarTexture.*` の `rawTextureData`（リニア RGBAHalf では `rgbaHalf`）に保存します。再ビルド時はこのデータを復元します。圧縮画像の `SetPixel` などによる画素編集は RGBA32 に展開します。PC 向けの Unilacrum は BC6H、RGBAHalf、RGBAFloat の Texture2D をこのデータから出力できます。

Standalone 向けの浮動小数点画像は `.meta` のプラットフォーム設定を読み、自動圧縮では BC6H、非圧縮では RGBAHalf を選びます。BC6H（24）、RGBAHalf（17）、RGBAFloat（20）の明示指定にも対応します。BC6H は負値とアルファを保持できません。BC6H の Texture2D は NPOT Scale 適用後の幅・高さがともに 4 の倍数で、ミップありなら両方とも 2 の累乗の場合に圧縮します。自動・明示ともに条件外では RGB24 に変換し、1 を超える値とアルファを失います。

Android と iOS のプラットフォーム設定で ASTC HDR（66〜71）を指定すると、リニアの RGBAHalf または RGBAFloat を astcenc で圧縮します。先に `bash Unilacrum/native/texture/build.sh` で ABI 2 のライブラリをビルドしてください。ミップなしではブロックに満たない端も圧縮し、ミップありで幅または高さが 2 の累乗でない Texture2D は RGBA32 に変換します。Unity 6000.0.67f1 で Android・iOS 向けの 6×8（ミップなし）、12×8・16×8（ミップあり）の ASTC HDR 6×6 指定を確認しました。端末での表示は未確認です。モバイルでの自動選択（ETC2 や LDR ASTC への変換）は未対応です。

BC6H または ASTC HDR に変換した Texture2D では `GetRawTextureData` は圧縮ブロックを返し、`GetPixel` と `GetPixels` は HDR 値を返します。変換前の単精度のミップ列は `sourceFloat`、半精度のミップ列は `rgbaHalf`（RGB24・RGBA32 に変換した場合は `sourceHalf`）に残し、テクスチャの編集後に古い原画像を再利用しません。半精度への変換時は ±65504 の範囲に収めます。

画像の [TextureImporter 設定](https://docs.unity3d.com/2022.3/Documentation/Manual/texture-type-default.html) から、2 のべき乗への変換、最大サイズ、アルファの生成、法線マップの緑チャンネル反転、[チャンネルの入れ替え](https://docs.unity3d.com/ja/2022.3/ScriptReference/TextureImporterSwizzle.html) を読み取ります。`--build-target` に対応する `Standalone`、`Android`、`iPhone` のサイズ上書きが有効な場合はその値を使います。拡大縮小は面積平均による近似です。.ulac は RGBA32 を保持し、モバイル向けバンドルの出力時に Unilacrum が自動設定の画像を ASTC 6×6 に圧縮します。

[マテリアルバリアント](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Material-parent.html) は `.mat` の親子関係をたどり、保存されたシェーダープロパティーの上書きを反映します。`m_ModifiedSerializedProperties` に従い、ライトマップ設定（2）、GPU インスタンシング（4）、両面 GI（8）、描画キュー（16）を個別に継承・上書きします。未知のビットや指定値の欠落がある場合、通常ビルドでは外部参照を保持し、厳密なアバター出力では原因を報告します。Local Test の `--preview-shaders` では警告を出し、未解決の項目だけ親の設定を使います。循環参照はエラーにします。

Renderer が FBX のメッシュだけを参照するときは、Unilacrum の `ImportMeshSource` でサブメッシュと変形を取り込み、マテリアルは Renderer のスロットから解決します。FBX そのものの PrefabInstance やマテリアル参照は別に読み込みます。最適化がリグ用の補助ノードを取り除いた場合、元の FBX 階層で編集後の Humanoid の記述を照合し、アバターに補助ノードを追加せずに `Animator.avatar` を保存します。

OBJ は ufbx で読み込みます。`g` ごとにルートの下に子を作り、グループ指定がない場合は `default` を使います。`usemtl` と `.meta` のマテリアル差し替えに対応します。外部 MTL とそこからの画像参照は読み込みません。

FBX のマテリアルは `.meta` にある名前とファイル ID、外部マテリアルへの差し替えを参照します。画像は FBX 内の埋め込みデータ、または FBX からの相対パスと `--assets` 内の登録パスが一致したものを読み取ります。埋め込み画像のデコードには `./build-ufbx.sh` でビルドする追加の読み出しライブラリを使います。未解決の画像がある材質は AAO に対して不明なシェーダーとして扱い、元の画像名を残します。

FBX の GameObject、Transform、コンポーネント、メッシュ、マテリアル、クリップの保存済み ID は Unilacrum の `FbxObjectIds` を参照します。クリップは `.meta` の `internalIDToNameTable`、`fileIDToRecycleName` またはクリップの `internalID` で解決します。登録にないテイクは名前と同名テイクの出現順から Unilacrum が生成する ID も照合します。GUID だけの簡易メタデータに限り、クリップが 1 個なら従来の ID `7400000` も使えます。ローカル座標、回転、スケール、BlendShape、表示状態などのカーブは Unilacrum がサンプル列から生成します。元の FBX の補間ハンドルの復元には対応していません。

Humanoid の FBX では、Unilacrum がボーン対応と基準姿勢から体の位置と回転、筋肉 95 本、手足の IK 目標を Animator のカーブに変換します。Action レイヤーなどで元の FBX とアバターのボーン名や階層が異なっていても、対象の部位マスクに従って再生できます。[往復テスト](src/tests/PrefabTests.cs) では、元の FBX を参照せずに Trace and Optimize で再ビルドし、頭の回転値と全身のカーブを検査します。

重み付きの `.anim` カーブは、Unilacrum の再生用にフレーム境界でサンプリングし、MA などの再ビルド用に元のキーフレームと重みを `mofuRunWeightedKeys` に残します。

AudioSource と [VRC Animator Play Audio](https://creators.vrchat.com/avatars/state-behaviors/) から参照する WAV、MP3、Ogg Vorbis は、`--assets` で解決した場合に PCM16 の `AvatarAudio.*` として収録します。対応形式はモノラルまたはステレオの 4–192 kHz です。MP3 は NLayer、Ogg Vorbis は NVorbis でデコードします。WAV は整数 PCM（8、16、24、32 ビット）と 32 ビット浮動小数点です。AudioSource と VRCSpatialAudioSource はプレイヤー向けの投影にも対応します。明示的な `Animator.Update` ではクリップの選択順、ステート入退場時の再生と停止、遅延、音量、ピッチ、ループを無音で評価します。バンドルには `VRCAnimatorPlayAudio` の再生設定とパスの変更を反映し、AudioSource と同じ音声ファイルを参照する場合は AudioClip を共有します。

子オブジェクトの Animator や旧形式の Animation に割り当てられたコントローラーとクリップも、解決できれば出力に収録します。旧形式の `.anim` は Animation ごとの相対パスを追跡し、対象が移動した場合は必要に応じて共有クリップを分けます。プレイヤー向けの `--project-components` では、子の Animator に設定された Generic / Humanoid の Avatar も、その子を起点に解決して収録します。別の VRCAvatarDescriptor を持つ入れ子のアバターは対象外です。旧形式の Animation を残す場合は既定の出力を使います。

`--project-components` では、旧形式の Camera と Light の省略項目や、Prefab 上書きで作ったパーティクルのバーストとカーブの省略値を補います。カメラの参照するテキスト形式の 2D `.renderTexture` は、割り当てとサンプラーの設定を `AvatarRenderTexture.*` に保存します。複数のカメラが同じサブアセットを参照していれば、出力も同じ描画先を共有します。

`--project-components` はメッシュ未指定の MeshRenderer と SkinnedMeshRenderer も、ボーンや境界、プローブの参照を含めて保存します。ルートの PipelineManager が複数あるときは、全フィールドが同じなら警告を出して 1 件にまとめ、設定が異なるときは変換を中止します。

パーティクルのテクスチャシートが無効かつグリッド方式の場合、`--project-components` はプロジェクトの画像に解決できる未使用の単一 Sprite 参照を件数付きの警告とともに省きます。画像が見つからない場合、有効なモジュール、Sprite 方式の変換は引き続き未対応の参照をエラーにします。既定の出力は参照を保持します。

Unilacrum の `BlendShapeTrack` では同名チャンネルの出現順 `NameOccurrence` も追跡します。ビルド中は重複するチャンネルを区別し、AAO のメッシュ統合や BlendShape 固定で名前や順序が変わった場合は、出力先のメッシュに合わせてトラックを更新します。名前だけで指定する MA・AAO の設定は最初のチャンネルを対象とします。

外部 Animator Controller を解決できない場合、元の参照を維持してアニメーションの対象になり得るオブジェクトや BlendShape を保護します。未解決レイヤーへ MA Merge Animator で追記するには `--assets` が必要です。明示的な置換は元のコントローラーを読み込まずに行えます。

AAO の `AssetDescription` はパッケージ内の定義に加え、`--assets` に含まれる `.asset` も読み取ります。Generic と VRChat 以外のプラットフォーム ID を指定した場合は、AAO の実験的な `TraceAndOptimizePlatformSettings` を同じディレクトリから検索します。プラットフォーム固有の外部 NDMF プラグインは実行しません。

AAO のプロジェクト設定を使う場合は、`--aao-settings ./ProjectSettings/AvatarOptimizerSettings.asset` を指定します。テキスト形式の [ignoredComponents](upstream/AvatarOptimizer/Editor/AvatarOptimizerSettings.cs) に登録した外部スクリプトは、GUID とファイル ID の両方が一致した場合に、そのビルドの依存関係の追跡対象から外れます。これらだけが参照するオブジェクトも削除の対象になり得ます。指定しない場合は、この設定ファイルを探しません。

Trace and Optimize の対象には未使用オブジェクトの削除、BlendShape の固定、PhysBone の整理、Animator の最適化、スキンメッシュとマテリアルスロットの統合、テクスチャの最適化があります。実行条件は [上流の設定](upstream/AvatarOptimizer/Runtime/TraceAndOptimize.cs) と各パスの解析結果に従います。入力に特定の設定を持たせる場合は、Unilacrum の `SceneNode` にコンポーネントのシリアライズ済みフィールドを追加できます。

```csharp
using Unilacrum;

var scene = new SceneDocument();
var avatar = scene.CreateGameObject("Avatar");
avatar.AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15",
    ("removeUnusedObjects", ComponentValue.Text("0")),
    ("optimizeAnimator", ComponentValue.Text("1")));
using var file = File.Create("avatar.ulac");
ScenePackage.Write(file, scene);
```

この例は設定だけを持つ最小シーンです。メッシュとコントローラーを組み立て、最適化前後の状態と Blend Tree を検査する例は [ControllerTests.cs](src/tests/ControllerTests.cs) にあります。

AAO の最適化ログでは、メッシュ、PhysBone、パーティクル、制約、Face Tracking などについて、互換 API で集計できる値の変化を確認できます。[VRChat の統計項目](https://creators.vrchat.com/avatars/avatar-performance-ranking-system/) を参考にしたビルド時の概算です。クライアントの Performance Rank は算出しません。ネイティブ制約を含む場合や循環がある場合は制約の深さを省略します。

### 最適化の判断を調べる

次の例では AAO による判定と画像の配置に関するトレースを他のログとともに `optimize.log` に、MA のリアクティブコンポーネントの診断結果を `reactive.json` に保存します。リダイレクトを使うときはビルドが済んだ実行ファイルを指定します。

```sh
./src/cli/bin/Release/net11.0/MofuRun avatar.ulac optimized.ulac --assets ./Assets \
  --trace-and-optimize --aao-trace TraceAndOptimizeDecision,OptimizeTexture \
  --dump-reactive >reactive.json 2>optimize.log
```

- `--aao-trace` は [AAO のトレース出力](upstream/AvatarOptimizer/Internal/Utils/Tracing.cs) を指定した領域で有効にします。カンマ区切りで `ApplyObjectMapping`、`BuildObjectMapping`、`AnimatorParser`、`TraceAndOptimizeDecision`、`OptimizeTexture`、`Assertions`、`OptimizationMetrics` を指定できます。全領域は `All` です。最適化そのものを有効にするオプションは `--trace-and-optimize` です。
- `--dump-aao` で AAO の診断結果を JSON として標準出力に送ります。`--dump-reactive` とどちらか一方を指定します。`configuration` に適用されたフラグと除外対象、`metrics` に AAO が集計した最適化前後の値（`before` と `after`）、`animation` に AAO が検出したプロパティの変化とその発生源、`stages` に AAO 処理中の依存関係、Animator の基点、レンダラーとマテリアルの情報を記録します。AAO 無効時は `enabled` が `false` になり、`stages` は空です。`textures.before` と `textures.after` ではレンダラーのマテリアルに使われる画像を重複なく列挙し、参照元のプロパティーを記録します。`bytes` はビルド時の画像形式でミップを含めて計算した値、`rgbaBytes` は RGBA32 に展開した画素の合計です。診断結果はローカルで生成し、外部へ送信しません。
- `--dump-reactive` はビルド成功時に上流の MA が生成した JSON を標準出力に送ります。入力の構成、処理段階や記録できなかった項目の情報を含みます。MA の診断用データで、アバター全体の保存には `.ulac` を使います。

`metrics` の `AABB` は静的メッシュとスキンメッシュを囲むワールド座標の境界です。`ParticleMaxMeshPolyCount` は各パーティクルシステムのメッシュ候補で最大の三角形数に最大粒子数を掛けて合計した上限推定値です。参照先が不明な場合、この項目は省略します。[VRChat の統計項目](https://creators.vrchat.com/avatars/avatar-performance-ranking-system/) に合わせた互換 API による集計です。パーティクルの放出形状と描画に使うメッシュも `--assets` から取得して出力に収録できます。

次の例では未使用コンポーネントの削除前後に残ったレンダラーを比較できます。各段階の `dependencies` には AAO が記録したエントリーポイントと参照先が含まれます。

```sh
./src/cli/bin/Release/net11.0/MofuRun avatar.ulac traced.ulac --assets ./Assets \
  --trace-and-optimize --dump-aao >aao.json
jq '.metrics | with_entries(select(.value.before != .value.after))' aao.json
jq '.stages[] | select(.stage == "AfterAutoMergeSkinnedMesh" or .stage == "AfterGcComponents") | {stage,renderers}' aao.json
```

### 入出力とオプション

ミップを含む非圧縮の画像が多いビルドでは、ScenePackage のシーン本体が大きくなります。CLI は読み書きに `ScenePackage.ExtendedAvatarSceneLimit`（1 GiB）を使用します。別のプログラムで大きな出力を読むときもこの上限を明示してください。

```text
MofuRun INPUT.ulac OUTPUT.ulac [PLATFORM] [--assets DIRECTORY | --project DIRECTORY] [--trace-and-optimize] [--trace-settings FILE] [--aao-settings FILE] [--project-components] [--local-test | --avatar-check | --avatar-build] [--allow-unsupported-components] [--preview-shaders [--surface-shaders]] [--aao-trace AREAS] [--dump-reactive | --dump-aao | --progress-jsonl] [--build-target TARGET] [--sync-from PRIMARY]
MofuRun --list-components
MofuRun --help
```

単体ビルドで `--progress-jsonl` を指定すると、標準出力に進捗を 1 行 1 JSON で逐次出力します。診断は標準エラーに出ます。`--timings` と併用できます。標準出力を使う `--dump-aao`、`--dump-reactive` とは併用できません。

```json
{"stage":"NDMF","detail":"Modular Avatar / ResolveObjectReferences","progress":0.21,"elapsedMs":535.2}
```

`stage` は Import、NDMF、Projection、Materials、Shaders、Write のうち実行する工程です。`detail` にパス名やマテリアルの処理件数などが入ります。`progress` は工程ごとの重みと処理順から求めた全体の進捗の目安です。成功時は Complete で 1 に達し、ビルド失敗時は Failed で直前の値を保持します。引数エラーなどで進捗が出ない場合もあるため、成否は終了コードで判定してください。

`elapsedMs` は CLI の計測開始からの経過時間（ミリ秒）です。NDMF のパス実行時は `detail` にツール名とパス名を出します。Complete と Failed の `tools` 配列には、NDMF のツール表示名（`name`）ごとに実行したパス数（`passes`）と NDMF が計測したパス実行時間の合計（`milliseconds`）を記録します。プラグイン解決や拡張機能の初期化などは NDMF 工程の時間に含み、パスの合計には含みません。

- アバターのルートは 1 つです。出力先は新規ファイルに限ります。入力や既存の出力は上書きしません。入力の隣に Unilacrum のシェーダー表記ファイル `入力名.ulac.licenses.txt` がある場合は `出力名.ulac.licenses.txt` にもコピーします。このファイルが既にある場合も書き出しを中止します。
- プラットフォームは入力コンポーネントから自動選択します。明示する場合は第 3 引数に `nadena.dev.ndmf.generic` または `nadena.dev.ndmf.vrchat.avatar3` を指定します。
- `--build-target` でビルド時の SDK 向け処理に渡す端末を指定します。`pc` が既定で、`android` と `ios` も選べます。通常の出力は ScenePackage です。
- `--allow-unsupported-components` は `--local-test`、`--avatar-check`、`--avatar-build` でのみ指定できます。未対応のスクリプトや出力できない未知のコンポーネントをビルド用の複製上で Missing Script として扱い、NDMF の初期パスで除外します。除外対象は標準エラーに警告します。未対応の非破壊ツールは実行されず、そのコンポーネントだけが参照していたオブジェクトは最適化で削除されることがあります。対応済みツールのエラーや必須アセットの検証には影響しません。
- 既定では元のコンポーネント形式を維持し、ビルド済みのアニメーション等は Unilacrum のスナップショットとして保存します。`--project-components` は対応する残存コンポーネントも Unilacrum のプレイヤー向けスキーマに変換します。スキーマにない型や解決できない参照がある場合は失敗します。出力形式はどちらも `.ulac` です。
- メニューのアイコン画像がない場合、通常出力では警告を出し、アイコンの参照に `MofuRun.MenuIcon.<GUID>:<fileID>:<type>` を保持します。画像と `.meta` を後から `--assets` に渡すと再解決します。`--project-components` を指定した場合は未解決のアイコンが残ると失敗します。
- VRChat のアバタールートで MA Merge Animator が元の Animator を削除した場合は、AAO が統合済みレイヤーを解析できるよう同じリグの Animator を補います。元のコントローラーは再追加しません。
- TrailRenderer と LineRenderer では色と幅の設定、マテリアル、線の頂点などを投影します。MA の Fingerpen では、保存後に CPU で軌跡の有効化と描画の切り替えをテストしています。軌跡の描画自体は行いません。外部マテリアルを含むデータはバンドル化する前に参照の解決が必要です。
- [VRCRaycast](https://creators.vrchat.com/avatars/avatar-components/raycast/) では、始点と結果の Transform、衝突レイヤー、MA が変更したパラメーター名を投影できます。MA のサンプルと公開プロパティーに基づく追加の型定義を [MofuRun 内の Unilacrum ライター](src/unilacrum/ComponentProjection.cs) で使います。追加定義のないライターではこの型を書き出せません。
- `--assets` で Animator から参照されたテキスト形式の Avatar（クラス ID 90 の `.asset`）を読み込めます。ヒューマノイドのボーン、基準姿勢、パス表を保存し、シーンの階層が省略されたアバターでも既存の `Animator.avatar` を利用します。
- `--project-components` では、専用のルートモーションボーンがない Generic リグについて、既存の `Animator.avatar` がなければビルド後の階層から実験的に生成します。MofuRun が生成した骨格表は再ビルドの際に更新し、外部から与えられた Generic リグのスナップショットは維持します。検証範囲は Unilacrum の書き出しまでです。
- PhysBone の統合で、スナップショットとファイル ID 形式のコライダーが混在する場合は、参照が必要な PhysBone とコライダーを Unilacrum のスナップショットに揃えます。この変換ではプレイヤーのスキーマにあるフィールドを保存します。
- `--list-components` はビルド用スクリプトの GUID と完全修飾型名をタブ区切りで表示します。登録は [ScriptCatalog.cs](src/Core/ScriptCatalog.cs) で確認できます。
- 終了コードは成功時に 0、処理失敗時に 1、引数不正時に 2 です。`MOFURUN_DEBUG=1` を設定するとパス名と例外の詳細を標準エラーに出力します。

ビルド診断は重大度、パス名、メッセージのキーと、参照がある場合は対象のオブジェクトパスを表示します。言語は実行環境の設定に従います。例えば `MOFURUN_LANGUAGE=ja-JP` で日本語、`MOFURUN_LANGUAGE=en-US` で英語を選べます。翻訳がない場合は上流のフォールバック規則に従います。

### MA Sync Parameter Sequence を使う場合

通常の構成は MA の SDK 3.11 向け分岐を使います。[上流の Sync Parameter Sequence パス](upstream/modular-avatar/Editor/SyncParameterSequence/SyncParameterSequencePass.cs) が必要な場合は、`-c Legacy` で MA の 3.10 向け分岐を有効にします。他の SDK スタブは共通です。

両方のアバターに同じ空でない `PipelineManager.blueprintId` と、同じ主端末を指定した MA Sync Parameter Sequence を設定します。次は PC を主端末にして、PC にだけある同期パラメーターを Android に補う例です。

```sh
dotnet run --project src/cli -c Legacy -- pc.ulac built-pc.ulac --build-target pc --trace-and-optimize
dotnet run --project src/cli -c Legacy --no-build -- android.ulac built-android.ulac --build-target android --sync-from built-pc.ulac --trace-and-optimize
```

主端末の出力には同期対象の設定を `MofuRun.ParameterSync` として記録します。各ビルドのレジストリはメモリ上にあり、`--sync-from` で渡した記録だけを読み込みます。副端末のみに存在する同期パラメーターや型の不一致は MA のエラーになります。

## 実装範囲

サブモジュールで NDMF 1.15.4、Modular Avatar 1.20.1、Avatar Optimizer 1.9.27-beta.0、TexTransTool 1.1.0-beta.9、TexTransCore 0.3.0-beta.2、TTCE-Wgpu 0.2.0 の各コミットを固定しています。[fetch.sh](fetch.sh) は `upstream/` の作業ツリーに変更があれば停止します。[ソリューション](MofuRun.slnx) 内の各ライブラリに列挙した上流のビルド関連ソースをコンパイルします。[BuildProfile.props](BuildProfile.props) が有効にする VRCSDK 向け分岐も含みます。

**テクスチャ圧縮の暫定対応**　同じ実行ファイルで `--build-target` を切り替えるため、[TargetCompression.targets](src/TargetCompression.targets) がビルド時に AAO の 2 ファイルと TTT の 1 ファイルを各プロジェクトの `obj` 配下にコピーし、[AAO 用](src/AAO/TargetCompression.patch)・[TTT 用](src/TTT/Runtime/TargetCompression.patch)の差分を `git apply` で適用します。変更は圧縮形式のプラットフォーム判定に限り、サブモジュールの作業ツリーは変更しません。上流更新で差分を適用できなくなるとビルドが停止します。上流が実行時の判定に対応したら、該当するプロジェクトの `TargetCompressionSource`、targets のインポート、差分ファイルを削除できます。

| 対象 | 主な処理 |
| --- | --- |
| NDMF | プラグイン解決、BuildStepPlan、BuildContext、拡張コンテキストの有効化と終了、オブジェクト追跡、Animator Services、エラー報告 |
| MA | Merge Armature、Bone Proxy、Scale Adjuster、Replace Object、Mesh Settings、Visible Head Accessory、移動・床・ワールド固定、制約変換、PB 関連、メニュー、パラメーター、Merge Animator、Merge Blend Tree、BlendShape Sync、リアクティブコンポーネント、Mesh Cutter、Native FT |
| TTT | TextureBlender、TextureConfigurator、SimpleDecal、SingleGradationDecal、MultiLayerImageCanvas、SolidColorLayer、LayerMask、AtlasTexture（UV 再配置、縮小、ミップマップ設定） |
| AAO | Trace and Optimize、Merge Skinned Mesh、Merge Bone、Merge PhysBone、各種メッシュ除去、BlendShape 固定・改名、マテリアル統合、テクスチャ制限、Make Children |
| VRCSDK スタブ | Avatar Descriptor、表情とパラメーター、Animator の振る舞い、PhysBone、Contact、Constraint、[Station](https://creators.vrchat.com/worlds/components/vrc_station/) の乗降位置と専用コントローラー、Head Chop、Raycast、Face Tracking などのビルド時データと参照 |

ビルド専用コンポーネントは処理後に除去します。認識できない外部スクリプトは実行せず、フィールドとローカル参照を保持します。固定した上流パッケージ内の未対応スクリプトは既定でエラーにします。

### 制約

- 互換 API の対象はアバタービルドです。NDMF のライブプレビュー用変更監視は起動せず、プレビュー専用のテストは検証対象から外しています。Editor の画面表示や描画、実機の物理演算、ネットワーク、VRChat へのアップロード、外部プラグインの動的ロードは CLI と互換 API の対象外です。
- `Animator.Update` を使う再生テストでは、MA Reactive Move が生成した位置・回転・スケールの [VRC 制約](https://creators.vrchat.com/common-components/constraints/) や、MA が変換した [Aim](https://creators.vrchat.com/common-components/constraints/vrc-aim-constraint/)・[Look At](https://creators.vrchat.com/common-components/constraints/vrc-look-at-constraint/) を評価します。時間をかけた追従やワールド固定を含む簡易シミュレーションです。ビルド時には制約をそのまま保存します。クライアントでの実行やネットワーク同期は検証範囲外です。
- 再生テストでは、ステートの入れ子、[トリガーの消費](https://docs.unity3d.com/2022.3/Documentation/Manual/AnimationParameters.html)、[Avatar Parameter Driver](https://creators.vrchat.com/avatars/state-behaviors/#avatar-parameter-driver) の Set・Add・Random・Copy を扱います。ローカルアバターとして評価し、乱数は再現のため固定シードを使います。レイヤーの重みや明示された Transform マスク、再生中のコントローラーを対象とする [Animator Layer Control](https://creators.vrchat.com/avatars/state-behaviors/#animator-layer-controller) のフェードも評価します。
- [ステート遷移](https://docs.unity3d.com/2022.3/Documentation/Manual/class-Transition.html) は固定時間・正規化時間でのクロスフェード、遷移先の開始位置、終了時刻の通過、Any State、割り込み順、同期レイヤーに対応します。マテリアルの切り替えは中間点で行います。評価は `Animator.Update` 1 回につき各ステートマシンで 1 回までの遷移を扱い、実機との数値一致は検証範囲外です。
- SDK 既定コントローラーは、`--assets` 内で [AAO が参照する GUID](upstream/AvatarOptimizer/Editor/Utils/VRCSDKUtils.cs) に対応するテキスト形式の `.controller` が見つかれば読み込みます。未提供のレイヤーには空の代替データを使います。未変更の代替データは出力時に既定へ戻します。SDK 固有のモーションは同梱していません。最適化の解析結果は参照できるデータに依存します。
- [VRChat のプロキシアニメーション](https://creators.vrchat.com/avatars/#proxy-animations) のうち `proxy_afk` と `proxy_tpose` は、ファイル未提供時に名前と SDK の識別子を保持するスタブとして扱います。カーブは含みません。
- SDK のジェスチャー用マスクがない場合、既知の 3 つの GUID に対し全身・左指・右指のスタブを用い、標準エラーに通知します。オリジナルの Transform 設定が必要な場合は `--assets` で対応する `.mask` と `.meta` を指定します。
- AAO に解析情報がある VRChat のモバイル向けシェーダーは、SDK 本体がなくても GUID と `.mat` の保存値を使って解析します。プロパティーの宣言がない場合、名前だけで保存値を削除する処理は行いません。
- [lilToon](https://github.com/lilxyzw/lilToon/blob/master/Assets/lilToon/Shader/lts.shader) は `.shader` と `.meta` から取得した GUID、シェーダー名、`_lilToonVersion` の既定値を、[AAO が対応する一覧](upstream/AvatarOptimizer/Editor/APIInternal/ShaderInformation.Liltoon.cs) と照合して、対応する場合にその解析を使います。Unilacrum.Prefabs が生成した GUID のない `AvatarShader.*` では、名前とバージョンに加えて `m_CustomEditorName` が `lilToon.lilToonInspector` であることを確認します。現在の対応上限は 45 です。判定に必要な情報とプロパティーの既定値は `.ulac` に保存されます。lilToon のエディター拡張はロードしません。
- ShaderLab の `Properties` を解釈できる `.shader` では、マテリアルの外部参照とともに、プロパティー宣言と `.mat` の値・テクスチャをスナップショットに格納します。シェーダーのプログラムは生成しません。宣言が不明な場合は未使用と断定せず外部参照を維持します。
- 対応する YAML、FBX、シェーダー、メッシュ形式には制限があります。汎用シェーダー実行には対応していません。UV は 8 チャンネル、各 2〜4 成分を扱います。
- UV の XY は Unilacrum の `SceneMesh` に、追加の Z または ZW はルートの `MofuRun.MeshUV.<メッシュ ID>` スナップショットに保存します。`uv0`〜`uv7` の各フィールドは頂点順のリトルエンディアンの単精度浮動小数点列です。MofuRun で再ビルドするときは全成分を復元します。標準の Unilacrum バンドルライターが出力するのは XY までです。
- Unity との比較や全アバターでの動作保証はありません。プレイヤー向けスナップショットに変換できても、Unilacrum 側のバンドルライターに未対応の機能があります。

## 検証

FBX のテストを含むため、先に `./build-cli.sh` で依存物と FBX インポーターを準備します。

```sh
dotnet run -c Release --project src/tests
dotnet run -c Release --project src/integration
dotnet run -c Release --project src/tests -- --corpus
dotnet run -c Release --project src/tests -- --bundle-corpus
dotnet run -c Release --project src/verification -- --noheader
```

- `src/integration` は Unilacrum の公開アセンブリを参照するホストで、Core からのビルドと PSD インポーターの接続を検査します。
- `src/tests` は [アセンブリ間の参照](src/tests/AssemblyTests.cs)、CLI、シーンの再読込、ビルド結果、参照の整合性、複数のシーンの Unilacrum バンドル書き出しを検査します。意図的なエラーのテストも含み、成功時の最終行は `PASS` です。
- `dotnet run -c Release --project src/tests -- --packages` で[追加パッケージの往復テスト](src/tests/PackageTests.cs)だけを実行できます。
- `--corpus` は上流のテスト・サンプル 122 プレハブを通常設定と Trace and Optimize 追加の両方で処理します。成功した出力は外部アセットディレクトリを指定せずに再ビルドします。エラーを期待するケースは [FixtureMatrix.cs](src/tests/FixtureMatrix.cs) に理由を列挙しています。
- `--bundle-corpus` は同じ 122 件に `--project-components` を適用し、再ビルド後に Unilacrum のバンドルライターを実行します。通常設定で 113 件、Trace and Optimize 追加時で 114 件が再ビルドに成功し、そのうち 108 件と 109 件がバンドル作成まで通ります。残る各 5 件はルート名、外部マテリアル、画像の欠落 のいずれかで書き出しが失敗することを確認します。
- MA の重み付きカーブの組み合わせを追加で検査するには `dotnet run -c Release --project src/verification -p:CurveStress=true -- --test=nadena.dev.modular_avatar.test.Tests.BlendShapeSyncRemapCurveTest` を使います。
- `dotnet run -c Release --project src/tests -- --vkd3d` でネイティブコンパイルとキャッシュの再利用、インクルード変更時の再ビルド、破損時の復旧を確認します。
- 信頼できるシェーダーの互換性調査には `dotnet run -c Release --no-build --project src/tests -- --shader-survey /path/to/shaders > survey.jsonl` を使います。Release ビルド後に実行してください。ディレクトリ内の `.shader` ごとに空のマテリアルから独自シェーダーの取り込みと D3D11 プログラム生成を試し、相対パス、結果（`compiled`、`unsupported`、`failed`）、理由、ジョブ数（`variants`）、キャッシュを含む経過時間（`ms`）を記録します。コンパイラの詳細は標準エラー出力に出ます。個別の失敗後も続行するので、結果の判定には JSONL の `status` を使ってください。lilToon はパッケージの `Shader` ディレクトリを指定すると同梱のヘッダーも使用します。専用インポーターによるソース生成、実際のマテリアルの全設定、描画の確認は含みません。
- Local Test の依存関係を用意した環境では `./with-lavapipe.sh dotnet run -c Release --project src/tests -- --local-test /path/to/jp.lilxyzw.liltoon` で合成 Humanoid に TTT と AAO を適用し、Multi・Fur・パーティクルを含むシェーダーコンパイル、簡易表示の明示指定、バンドルの新規作成、更新と失敗時の保護を検査できます。lilToon 2.4.1 で確認しています。
- MA Native Facial Tracking の設定では、上流の Inspector から自動入力、Descriptor とのコピー、表情ごとの部分編集、Prefab の継承、取り消しとやり直しを検査します。テスト用の入力と選択、イベント処理をメモリ上で実行します。レイアウトや描画の再現は対象外です。
- `src/verification` は上流のテストソースを選んで直接コンパイルし、NUnitLite で実行します。AAO のエンドツーエンドテストやプレハブの上書き、NDMF の Animator 再有効化や MA のリアクティブコンポーネントも含みます。[UpstreamTests.csproj](src/verification/UpstreamTests.csproj) に対象ファイルを列挙しています。作業ディレクトリには一時プロジェクトを使います。
- AAO の `RISNoRoot` と `RISWithRoot` は、パッケージ外のクリップを参照します。[テスト環境](src/verification/AAO.cs) では `--project` と同じ方法で読み込み、欠落する 2 クリップと参照 3 箇所を照合してから、上流のテストで最適化後のコントローラーを比較します。`--corpus` は `--assets` で同じサンプルを読み込み、依存不足をエラーとして検出できることも確認します。

## ライセンス

MofuRun は **AGPL-3.0-or-later**（[GNU Affero General Public License 第 3 版](LICENSE) またはそれ以降の版）で配布します。第三者のソースには各配布元のライセンスが適用されます。上流のライセンス文書をビルド出力の `licenses` にコピーします。Unilacrum の `LICENSE`、`AdditionRef-Unilacrum-Unity-VRCSDK-exception.txt`、`packaging/ThirdPartyNotices.md` は指定したソースに存在するものをコピーします。Unilacrum 本体の利用・配布条件は参照する版で別途確認してください。
