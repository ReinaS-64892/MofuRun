<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->

# MofuRun の開発方針

MofuRun の目的は **NDMF と OSS の NDMF ツールによるアバタービルド** に限る。Unilacrum の ScenePackage（`.ulac`）を読み、上流のビルドパスを実行し、結果を新しい `.ulac` に書き出す。この往復を本リポジトリの責務とする。

## 実装範囲の判断

- 機能を追加する前に、必要とする上流のパスやコンポーネント、または解決したい入出力・検証上の問題を特定する。現在の重点は Modular Avatar（MA）と Avatar Optimizer（AAO）で、特に AAO の Trace and Optimize を優先する。
- 互換性の基準は、取り込んだバージョンの NDMF と各上流プロジェクト（VPM パッケージなど）が提供するビルド機能とする。上流でもできないことを MofuRun 独自の処理で補う必要はない。上流の制限と、MofuRun の互換 API や入出力の不足による失敗を切り分け、判断できない場合は未確認と伝える。
- UnityEngine・UnityEditor の互換 API と VRCSDK スタブは、上流ソースを無改変でコンパイルし、ビルド結果を生成・保存・検証するのに必要な範囲で実装する。例えば AAO が削除の可否を判断するために PhysBone の参照を扱う。揺れの物理演算を再現する必要はない。
- 既存のプレビュー、Inspector、アニメーション評価も上記の目的に限定する。汎用の Unity 実行環境やエディター、VRChat クライアント、汎用アセット変換器の開発は対象外とする。バンドル作成は Unilacrum 側に任せ、MofuRun では出力の互換性検証に利用する。
- TexTransTool（TTT）はプレリリース（`-beta` タグや `dev` ブランチ）を採用する。対応する TexTransCore（TTC）と組にしてサブモジュールで検証済みのコミットを固定する。更新時は無改変の TTCE-Wgpu と組み合わせ、Lavapipe 上で `--ttce` と `--ttt` を実行する。
- TTT の旧形式のセーブデータ移行と FaceTune の旧形式の表情データ移行は対象外とする。ビルド用の複製上でもマイグレーターを実行せず、上流の旧形式に関する警告を利用者に伝える。
- 実行する NDMF ツールは OSS に限る。入力に含まれる未知のスクリプトや外部 DLL は実行しない。未解決の参照は可能な限り保持し、解析できないことを理由に未使用と判定しない。安全に出力できない場合は原因を報告する。

## 上流と互換実装

- サブモジュールで固定した `upstream/` のビルド関連ソースを `MofuRun.slnx` 内のライブラリから直接、無改変でコンパイルする。上流へのパッチやビルド時のソース書き換えは行わない。パスの順序や最適化の判断は上流に任せる。MofuRun は互換 API を提供し、ScenePackage と上流が扱うオブジェクトを相互に変換する。
- MofuRun の実装・ビルド・実行・通常のテストは Unity 本体や Unity・UnityEditor・VRCSDK の DLL に依存させない。OSS ソース、公開仕様、利用権限のあるテストデータを用いる。Unity や UnityEditor のバイナリを逆アセンブル、逆コンパイルするなど、直接リバースエンジニアリングしない。
- 差分の原因を確かめる検証に限り、必要最小限の範囲で Unity Editor を起動し、公開 API で入力や出力を観測・キャプチャしてよい。小さな再現データと使い捨てのプロジェクトを優先し、入力の原本を変更しない。検証専用の依存関係やキャプチャを通常のビルドに含めない。
- Unilacrum の参照先は環境変数 `Uni` で指定した絶対パスを最優先する。未指定なら `Unilacrum` サブモジュールを使う。必要な機能がないときに別のチェックアウトへ自動で切り替えない。
- 変更先は責務で決める。アセットのインポート、参照解決、ScenePackage の読み書き、バンドル生成など Unilacrum が担う処理は、個別の依頼がなくても Unilacrum 側を改善する。変更したリポジトリごとに開発ルールに従って検証・コミットし、両者の接続も確認する。NDMF ツールの実行や互換 API、ビルド時の診断は MofuRun で扱う。
- AnimatorState・BlendTree の Motion の参照解決と FBX 内のクリップ ID の照合、再生用カーブへの変換は Unilacrum に任せる。MofuRun ではビルド時の警告や AAO の参照解析にその結果を使う。
- ScriptedImporter が生成した階層とサブアセットの ID は Unilacrum の `PrefabImportContext` に任せる。MofuRun で採番規則を複製せず、上流の識別子、名前、型、順序を渡す。インポーターの変更時は `dotnet run -c Release --project src/integration` で実際の Unilacrum ホストとの接続も検証する。
- MofuRun のライセンスは **AGPL-3.0-or-later**。第三者のライセンス、著作権表示、入力に付随するライセンス表記を維持する。

## アセンブリの境界

- [MofuRun.slnx](MofuRun.slnx) の CLI（`src/cli/`）は Core の公開 API を使う。ScenePackage との変換やビルド全体の制御は `src/Core/` に置く。
- `src/Compatibility/` は UnityEngine、UnityEditor、VRCSDK の互換 API を担当する。各ツールや Core へのプロジェクト参照を作らず、シーン固有の状態は `EditorContext`、上流に委ねる処理は `EditorPackages` を介して受け取る。
- `src/EditorSupport/` は CLI で省略したツール固有のエディター機能を補う。ツールや Core を参照せず、上流が必要とする最小限の API を提供する。ビルドパスの実装はここに置かない。
- TTT と TTCE-Wgpu の接続は `src/TexTransSupport/` に置く。Runtime 側は TexTransCore と互換 API の型変換、Editor 側は TTT Runtime を使うデバイス管理と読み戻しを担当する。Vulkan デバイスを利用できる環境を基本とする。TTT のコンポーネントがないアバターでも、AAO などの NDMF ツールがテクスチャを処理するときは TTCE 経由で Vulkan を使用してよい。
- `src/NDMF/`、`src/MA/`、`src/AAO/`、`src/TTT/` の各ツールアセンブリは上流のソースだけで構成する。上流の型への `partial` 追加や互換層の内部 API への依存を避け、必要な接続は外に置く。[src/Upstream.targets](src/Upstream.targets) がコンパイル対象を検査する。`src/ttce/` の Rust 生成バインディングは `build-ttce.sh` で上流の生成結果との一致を確認する。
- ツールを追加するときは上流ソースとリソースをプロジェクトで選択し、Core の `BuildPackages` と `ScriptCatalog`、[依存関係のテスト](src/tests/AssemblyTests.cs) も確認する。
- アセンブリや参照を変更したら `dotnet build MofuRun.slnx -c Release` で検証プロジェクトを含めてビルドする。共有するコンパイル条件は [BuildProfile.props](BuildProfile.props) と [src/Directory.Build.props](src/Directory.Build.props) にある。

## 検証

- [README のビルド手順](README.md#ビルドと実行) に従い、変更に応じて [検証手順](README.md#検証) を選ぶ。文書だけの変更では記述と差分を確認する。
- ビルド処理の変更は、実際の上流パスを通し、出力した `.ulac` を再読込して結果と参照を確認する。CLI と往復のテストは `src/tests/`、上流のテストは `src/verification/` にある。
- Trace and Optimize に影響する場合は、通常時と有効時の両方で、削除・統合の対象と残すべき参照を確認する。`dotnet run -c Release --project src/tests -- --corpus` で両条件の再ビルドを検査できる。失敗、スキップ、未検証の範囲は区別して報告する。

## コミット

- コミットメッセージは既存の例にならい、原則として英語で書く。
- 作業開始時とコミット前に `git status --short` を確認する。自分の変更だけをファイルまたは差分単位でステージし、`git diff --cached` と `git diff --cached --check` で確認する。既存の作業や生成物を巻き込まない。
- 実装と関連するテスト・文書を意味のある単位にまとめ、検証できた区切りごとにローカルでコミットする。変更内容が分かる件名を付け、次の著者・コミッター情報を使う。

  ```sh
  git -c user.name='OpenAI Codex' -c user.email='codex@openai.com' -c commit.gpgSign=false \
    commit --author='OpenAI Codex <codex@openai.com>' -m 'Describe the change'
  ```

- `git fetch` と `git pull` は必要に応じて行ってよい。`git push` など外部への送信はユーザーに委ねる。GitHub や `gh` でユーザー本人の認証情報を使わない。
