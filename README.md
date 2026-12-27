# MofuRun

Unilacrum の ScenePackage（.ulac）を読み、NDMF が解決した順でアバターの一部のビルド処理を実行し、新しい ScenePackage を書き出す CLI。Unity、UnityEditor、VRChat SDK のインストールや DLL は不要です。

## 実行

.NET 11 SDK、Git、Bash と、通常は `~/Unilacrum` にある Unilacrum ソースを使います。検証した Unilacrum は `a2c13e313e673ad1c253cdeaaaac6d496ce02efa` です。別の場所を使う場合は環境変数 `Uni` にそのリポジトリの絶対パスを設定してください。

```sh
./fetch.sh
dotnet build -c Release
dotnet run -c Release --no-build -- avatar.ulac built.ulac
dotnet run -c Release --project tests
```

入力は Prefab 展開済みでルートが一つの SceneDocument です。出力先は新規ファイルに限ります。第3引数で Platform Filter の照合先を変更できます。既定値は `nadena.dev.ndmf.generic` です。プラットフォーム名を指定しても SDK の処理は追加されません。標準エラーに実行パスを表示し、成功時は 0、処理失敗時は 1、引数の数が不正な場合は 2 を返します。

## 実装範囲

`fetch.sh` は NDMF、Modular Avatar、Avatar Optimizer のコミットを固定して取得し、変更があれば停止します。`MofuRun.csproj` に列挙した上流 C# ソースを直接コンパイルします。パッケージ全体のコンパイルや上流のプラグイン登録処理には未対応です。

* NDMF の Fluent API、属性、モデル、PluginResolver、TopoSort、BuildStepPlan を使用します。MofuRun が対象パスを登録し、BuildContext、EditorOnly 除去、階層、座標変換、メッシュ参照などの必要な API を提供します。
* MA の Platform Filter、Move To、Remove Vertex Color を実行します。共有メッシュの色は複製側で削除します。
* AAO の Make Children（早期・後期）と Remove Zero Sized Polygon を実行します。後者はスキン付きメッシュの頂点位置、重み、ブレンドシェイプ差分を上流の判定に渡します。全ての面が消える場合はエラーにします。
* Unilacrum はコアのソースとスキーマを直接組み込みます。削除とメッシュ変更は partial class で行い、Unilacrum のチェックアウトには書き込みません。

両ツールの Runtime 以下の .cs.meta から取得した GUID で MonoBehaviour を識別します。既知の未対応スクリプト（Merge Armature、Trace and Optimize など）はエラーになります。それ以外のスクリプトは実行せず保持します。削除されたノードへの任意のスクリプト参照や、親変更に伴うアニメーションパスの修復は行いません。非一様スケールと回転でせん断が発生する階層では変換が一致しない場合があります。プレビュー、汎用の拡張コンテキスト、Animator 統合、メッシュ結合、ビルド後の不要アセット回収には未対応です。

テストは小規模なシーンを生成し、別プロセスで CLI を実行して出力を再読込します。階層と座標、コンポーネントの保持と削除、共有メッシュ、変形する面の保持、未対応スクリプト、循環、上書き拒否を検査します。Unity との比較試験は行いません。

## ライセンス

MofuRun は AGPL-3.0-or-later です。第三者のソースは各配布元のライセンスに従います。NDMF、MA の使用コード、AAO は MIT、Unilacrum は MPL-2.0 です。ビルド時に各プロジェクトのライセンス文書を出力先の licenses にコピーします。
