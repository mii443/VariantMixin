# Variant Mixin (`dev.mii.variant-mixin`)

ベース Prefab から派生した複数の VRChat 衣装 Prefab Variant に対し、カメラギミック等を導入済みの Prefab Variant（Source Variant）の差分を **NDMF ビルド時に非破壊で合成** する Unity / VRChat ツールです。

- **編集時**: 対象アバター配下に空の GameObject と `VariantMixinComponent` を配置するだけ。Source Variant の編集内容が全衣装へ自動追従します。
- **ビルド時**: Source Variant アセットを直接解析して移植計画を生成し、追加要素の複製・移植と参照再バインドを行います（一時インスタンス生成や `UnpackPrefabInstance` は行いません）。

## 動作環境

- **Unity**: `2022.3.22f1`
- **VRChat SDK - Avatars**: `3.10.7`（`>=3.10.7 <4.0.0`）
- **NDMF (`nadena.dev.ndmf`)**: `1.15.4`（`>=1.15.4 <2.0.0`）
- **Modular Avatar (`nadena.dev.modular-avatar`)**: `1.20.2`（任意依存・未導入環境でも動作）

## 使い方

1. **ポン置き用 Mixin Prefab を作成する（推奨）**
   - Project ウィンドウでギミック導入済みの Prefab Variant を右クリック
   - `Create > Variant Mixin > Create Mixin Prefab from Variant` を実行
   - 生成された `<Variant名>_Mixin.prefab` を衣装アバター配下に配置
2. **手動で配置する場合**
   - 衣装アバター配下に空の GameObject を作成し、`Add Component` → `Variant Mixin > Variant Mixin Applier` を追加
   - `Source Variant` にギミック導入済みの Prefab Variant アセットを指定（多段 Variant の場合は必要に応じて `Base Prefab` を指定）
3. **事前確認とビルド**
   - Inspector の **Preview Diff** ボタンで移植予定（`OK` / `MissingParent` / `NameConflict`）を確認（シーンは Dirty になりません）
   - NDMF ビルド時に `FirstChance` で合成します。VRCLens MA Installer を導入している場合はその処理より先に合成し、Modular Avatar の `Resolving` までに反映します。

## 機能一覧

### v0.1（実装済み）
- 追加 GameObject サブツリーの移植（非アクティブ GO 状態の維持含む）
- Base 既存 GameObject への追加 Component 移植（`RequireComponent` 再利用・除外競合撤回対応）
- サブツリー内部・Base 外部・Added Component 間の参照再バインド（`ManagedReference` ID 0 循環安全走査）
- Base 基準の厳格 `HierarchyLocator`（同名兄弟対応・0番目フォールバックなし・改名ボーン対応）
- 多段 Prefab Variant 継承対応
- 複数 Mixin の `priority` 順安定適用
- Modular Avatar（`MA Merge Animator` / `MA Menu Installer` / `MA Parameters` 等）連携
- `EditorOnly` / `PipelineManager` / `VRCAvatarDescriptor` / 複製 GO の Missing Script の自動サニタイズ
- エラー時の Mixin 単位トランザクションロールバック & `finally` クリーンアップ
- Inspector リアルタイム検証・非 Dirty 差分プレビュー・右クリック Prefab 生成メニュー

### v0.2（実装済み）
- ネスト Mixin（深さ優先再帰・祖先 GUID スタック循環検出・最大再帰深度 8・Added Subtree / Added Component 両対応）
- 既存 Component / 非ルート GameObject の Property Modifications（三者比較 + Base 基準参照正規化 + 配列全体比較 + `ConflictPolicy` + ロールバック復元）
- Inspector での v0.2 オプション設定およびネスト Mixin・Property Modifications 非 Dirty プレビュー

## パッケージ構成

```text
Packages/dev.mii.variant-mixin/
├── package.json
├── Runtime/
│   └── VariantMixinComponent.cs
├── Editor/
│   ├── VariantMixinPlugin.cs
│   ├── VariantMixinPass.cs
│   ├── Models/
│   ├── Pipeline/
│   └── Inspector/
└── Tests/
    ├── Editor/VariantMixinTests.cs   # EditMode 自動テスト（全57ケース）
    └── Runtime/
```

## テスト

Unity の **Test Runner（EditMode）** から `dev.mii.variant-mixin.tests.editor` の全 57 ケースを実行できます。

## ライセンス

[MIT License](LICENSE)
