# ShapeChange Shader

VRChat の PC 版で、アバターを立方体、球体、円柱、反物などへ変形できます。**Avatar 版**は自分のアバターに変形を組み込みます。**Worlds 版**は、来場者の衣装と表情をワールド内の立方体に映します。

[Avatar 版を始める](#avatar-版) ・ [Worlds 版を始める](#worlds-版) ・ [困ったとき](#困ったとき)

| やりたいこと | 使うもの | 最初に試せること |
| --- | --- | --- |
| 自分のアバターを変形する | **ShapeChange Shader** を Avatars プロジェクトへ | 16形状から使うものを選び、VRChat の Expressions で切り替える |
| 来場者が手持ちのアバターのまま参加できるギミックを作る | **ShapeChange Worlds** を Worlds プロジェクトへ | ボタンを押した本人の表情と姿勢を、観察者の画面に立方体として映す |
| ワールドのボタンで対応アバターそのものを変形する | **ShapeChange Shader** と **World Avatar Contact** サンプル | Contact 設定済みのアバターで、ボタンを押してその場で形状を切り替える |

動作確認の基準は **Unity 2022.3.22f1**、**Built-in Render Pipeline**、**PC 版 VRChat（Windows・DX11）**です。

## VPM リポジトリを登録する

1. [VPM リポジトリの案内ページ](https://radiann-kswg.github.io/VRCShader_ShapeChange/)で **VCC / ALCOM に追加する** を押し、起動したアプリで登録します。
2. 手動で登録する場合は、VCC の **Settings → Packages → Add Repository**、または ALCOM の **パッケージ＆テンプレート → VPMリポジトリを追加** に次の URL を入力します。

   ```text
   https://radiann-kswg.github.io/VRCShader_ShapeChange/index.json
   ```

Avatar 版 **1.4.1** では、Expressions の切り替え時に別の形状が一瞬映る問題と、視点によって顔やメッシュが消える問題を修正しました。独立した **ShapeChange Worlds 0.2.0** は [Worlds 版の手順](#worlds-版)からソースを導入できます。 [VPM の配布一覧](https://radiann-kswg.github.io/VRCShader_ShapeChange/index.json)

### Avatar 版をソースから導入する

Avatar 版のソースを使う場合は、このリポジトリをクローンします。同じパッケージを VPM から導入済みの場合は VCC または ALCOM でパッケージを外し、Unity の **Window → Package Manager → ＋ → Add package from disk…** でクローン先のルートにある `package.json` を選びます。 [Unity のローカルパッケージ](https://docs.unity3d.com/2022.3/Documentation/Manual/upm-ui-local.html)

## Avatar 版

![Tポーズの元アバターから変形用の複製を作り、VRChat で形状を切り替える流れ](Documentation~/figures/avatar-setup.png)

### 導入とプレビュー

**準備するもの**は Avatars SDK を導入した Unity プロジェクトと Humanoid アバターです。素材は Standard の Opaque または対応する lilToon を使います。lilToon は 2.4.1 で確認しています。

1. Unity を閉じ、VCC の **Manage Project** または ALCOM の **管理** で **ShapeChange Shader 1.4.1** 以降を追加します。旧版を導入済みの場合は同じ画面で更新します。ALCOM では **適用** を押します。
2. Unity で対象のアバターを T ポーズにし、Hierarchy でアバターのルートを選びます。**Tools → ShapeChange → Setup Avatar** を開き、**複製してセットアップ** を押します。ここで変形用のメッシュ、素材、クリップが生成されます。
3. **操作する複製** に新しいアバターが入っていることを確認します。**形状** で **立方体** を選び、**変形（On / Off）** を切り替えます。On で立方体、Off で元の外観が表示されれば、Unity での準備は完了です。

### Expressions に形状を登録・解除する

1. **Setup Avatar** の **操作する複製** にシーン内の変形用アバターを指定します。
2. **形状** で使いたいモードを選び、**現在の形状を Expressions Menu に追加** を押します。たとえば立方体・膨体・真球・コイン・反物なら、Mode 00・03・04・08・15 を順に追加します。ワールドのボタンでも変形させる場合は、初回の組み込み時に [Contact の手順](#対応アバターをワールドの-contact-で変形する) を使います。
3. 登録を外すときは、その形状を選び **現在の形状を Expressions Menu から解除** を押します。最後の登録を解除すると **ShapeChange** が Expressions から消えます。変更後はシーンを保存します。

旧版の1形状登録は、最初の追加・解除で移行します。追加した場合は元の登録も引き継ぎます。

登録した形状は、複製の素材とリグを共用します。形状の大きさ、衣装の重なり保持、腕・脚の扱いは、各形状が対応する項目に反映されます。登録後は共用する設定と Unity 上の四肢の姿勢を確認して保存します。VRChat で骨の姿勢を切り替える場合は、姿勢クリップを Animator に組み込みます。Mode 14・15 には閉じた補助メッシュと外観の焼き込みが必要です。 [16形状と設定項目](Documentation~/usage-reference.md#使用方法) ・ [姿勢クリップの組み込み](Documentation~/usage-reference.md#vrchatのanimator)

### VRChat で切り替える

1. VRChat SDK の Builder で **変形用の複製**を選び、Windows 向けに **Build & Test** します。
2. テストアバターを着用し、**Expressions → ShapeChange** を開きます。登録した形状を選ぶと変形し、別の形状を選ぶと切り替わります。選択中の形状をもう一度押すと元の外観に戻ります。登録が9形状以上の場合は、**次の形状** で後続のページを開けます。
3. 変形中に歩いたり、いつもの表情を切り替えたりして、鏡で動きと瞳・口・衣装を確認します。アップロードする場合も、Builder で同じ複製を選びます。 [形状ごとの移動アニメーション](Documentation~/usage-reference.md#形状ごとの移動アニメーション) ・ [VRChat のローカルアバターテスト](https://creators.vrchat.com/avatars/#local-avatar-testing)

## Worlds 版

![Worlds 版ではボタンを押した本人が撮影ブースへ移ります。観察者にはその人の衣装や表情が立方体に映り、本人は RETURN で戻れます。](Documentation~/figures/worlds-capture.png)

### サンプルを入れる

**準備するもの**は Worlds SDK **3.10.6** の Unity プロジェクトです。パッケージの対応範囲は **3.10.6 以上、3.11.0 未満**です。

1. このリポジトリをクローンします。Worlds プロジェクトの Unity を閉じ、リポジトリの `Worlds~` フォルダーの中身を、導入先の `Packages/net.numbertales-radiann.shapechange.worlds/` にコピーします。コピー先の直下に `package.json` があることを確認します。 [Unity の埋め込みパッケージ](https://docs.unity3d.com/2022.3/Documentation/Manual/upm-embed.html)
2. Unity を開き、**Window → Package Manager** で **ShapeChange Worlds** を選びます。**Samples** から **Avatar Cube Preview** を **Import** します。
3. インポートした **Avatar Cube Preview** シーンを開きます。サンプルは `Assets/Samples/ShapeChange Worlds/0.2.0/Avatar Cube Preview/` にあります。

### 二人の視点で確認する

1. **VRChat SDK → Show Control Panel → Builder** で **Build & Test Your World** を選びます。**Clients** を **2** にし、**Force Non-VR** をオンにして **Build & Test** を押します。 [VRChat SDK の Build & Test](https://creators.vrchat.com/worlds/udon/using-build-test/)
2. 一方で **BECOME A CUBE** を押します。押した本人の画面は撮影ブースへ移り、もう一方では本人の衣装と顔が立方体に表示されます。アバターへの追加設定は不要です。
3. 撮影ブースにいる本人が着席・起立やフェイスサインの切り替えを行います。観察者は立方体の高さ、衣装、顔の動きを確認します。本人が **RETURN** を押すと、元の場所に戻ります。

制作シーンへ入れるときは、パッケージの `Runtime/Prefabs/Avatar Cube.prefab` を配置します。サンプルの参加枠は一人分です。撮影中の本人の視点と声はブースに残るため、ブースには出口を残し、他のプレイヤーが入り込まない場所に置きます。観察者のアバター表示設定によって投影できない場合があります。 [Prefab の導入と検証範囲](https://github.com/radiann-kswg/VRCShader_ShapeChange/blob/main/Worlds~/README.md)

### 対応アバターをワールドの Contact で変形する

**着用中の対応アバターをその場で変形させる**場合の手順です。Avatars と Worlds の両プロジェクトに、**World Avatar Contact** サンプルを含む **ShapeChange Shader 1.4.0** 以降を導入します。 [VPM リポジトリの登録](#vpm-リポジトリを登録する)

1. **Avatar 側**では Avatars / Base SDK 3.10.0 以降を使います。シーン内の複製で最初に登録する形状を選び、**現在の形状を Menu とワールド Contact に追加** を押します。Expressions の登録形状は後から追加・解除できます。Contact からは全16形状を選べます。シーンを保存し、複製をビルドします。
2. **World 側**では Worlds SDK 3.10.6 のプロジェクトに **World Avatar Contact** サンプルをインポートします。**Tools → ShapeChange → Create World Contact Demo** で操作ボタンを作成します。
3. **VRChat** で対応アバターを着て **Shape 00** を押すと立方体に変わります。**Shape 01**〜**Shape 15** で別の形状に切り替え、**Off** で元に戻します。

対応アバターを検出するパネルでは `NTShapeChangeAvatarReady` の登録信号を使います。以前に16形状の Contact を設定したアバターには、ルートを選び **Tools → ShapeChange → Add Avatar Ready Contact** で信号を追加し、アバターを再アップロードします。 [サンプル手順](Samples~/World%20Avatar%20Contact/README.md) ・ [タグと表情の検証](Documentation~/usage-reference.md#対応アバターをワールドの-contact-で変形する)

### ワールドの別の使い方

- **ミラーとカラーパネルに16形状を表示する**場合は、ShapeChange Shader の **World Avatar Projector** サンプルを使います。来場者は着用アバターへの追加設定なしで参加できます。 [World Avatar Projector](Samples~/World%20Avatar%20Projector/README.md)
- **ワールドに置いたモデルを変形する**場合は、Setup Avatar で作った Prefab と形状クリップをシーンの Animator から操作します。 [ワールド内に配置したモデルの形状変化](Documentation~/usage-reference.md#ワールド内に配置したモデルの形状変化)

## 困ったとき

| 状況 | 確認すること |
| --- | --- |
| Avatar のセットアップが進まない | Humanoid の状態、素材、UV5〜8 の使用状況を Setup Avatar の診断欄で確認します。lilToon を後から入れた場合はパッケージを **Reimport** します。 |
| Unity で変形できるが VRChat のメニューに出ない | Setup Avatar で形状を登録してシーンを保存し、SDK で同じ複製をビルドします。VRChat の **Expressions → ShapeChange** を開きます。 |
| 別の形状が一瞬映る、視点を動かすと顔や髪が消える | 1.4.1 以降に更新します。旧版の複製は SDK のビルド時に描画範囲を補正します。Unity のプレビューにも反映するには **Setup Avatar** で対象を選び、**既存の複製の描画範囲を修正** を押してシーンを保存します。Expressions の再登録は不要です。 |
| 形状を追加するとメニューや同期枠の不足が出る | Expressions のルートに ShapeChange 用の1枠を確保してください。形状の切り替えには同期 Int の8ビットを使います。旧版の Bool から移行する場合に増えるのは7ビットです。 |
| Worlds の立方体が出ない、顔が映らない | 二つの PC クライアントを同じテストルームへ入れます。押した本人がブースへ移ったことと、観察者のアバター表示・Safety 設定を確認します。 |
| ワールドの **Shape 00** を押しても変形しない | **World Avatar Contact** のシーンで、Contact を追加した対応アバターを着用しているか確認します。登録者専用パネルでは追加の登録信号も確認します。 |
| `Assembly with name 'ShapeChange.Editor' already exists` が出る | Unity を閉じ、VPM 版を 1.0.1 以降へ更新します。旧 `.unitypackage` の配布ファイルを別の場所に移していた場合は、その場所の旧配布ファイルをプロジェクト外へ退避します。編集済みファイルは先にバックアップします。 |

## 詳細資料

- [Avatar のパラメーター、顔・四肢・アクセサリーの設定](Documentation~/usage-reference.md#使用方法)
- [既存 FX、Animator への手動組み込み](Documentation~/usage-reference.md#vrchatのanimator)
- [ShapeChange Worlds の表示、制約、PC 実機検証](https://github.com/radiann-kswg/VRCShader_ShapeChange/blob/main/Worlds~/README.md)
- [Unity の検証メニューと出力ファイル](Documentation~/usage-reference.md#検証)

VPM CLI では `vpm add repo https://radiann-kswg.github.io/VRCShader_ShapeChange/index.json` で登録し、`vpm add package net.numbertales-radiann.shapechange -p "<導入先のプロジェクト>"` で Avatar 版を追加できます。

## 開発用リポジトリからの更新

開発プロジェクトから、**Tools → ShapeChange → Export Shader Only** の配布対象を取り込みます。

```sh
py .github/scripts/sync_from_dev.py <開発用リポジトリのルート>
```

Avatar 版はルートの `package.json` のバージョンを上げ、`main` への push でリリースを作成します。Worlds 版は `Worlds~/package.json` を更新し、`package: worlds` を指定して Release ワークフローを手動実行します。どちらも共通の VPM 一覧に掲載されます。 [Release ワークフロー](https://github.com/radiann-kswg/VRCShader_ShapeChange/blob/main/.github/workflows/release.yml)

## ライセンス

[MIT License](LICENSE.md)。lilToon のカスタムシェーダー機構を使っています。 [サードパーティーの表記](THIRD-PARTY-NOTICES.md)
