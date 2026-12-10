# World Avatar Contact

ボタンを押した人の対応アバターを、その場で形状変化させる Worlds SDK 3.10.6 向けサンプルです。

1. アバター制作側で Setup Avatar の **現在の形状を Menu とワールド Contact に追加** を使い、対応アバターを用意します。
2. ワールド制作側で Package Manager から **World Avatar Contact** をインポートします。
3. `Tools > ShapeChange > Create World Contact Demo` を実行し、生成されたパネルを作業シーンに配置して保存します。
4. PC 版 VRChat で `Shape 00`〜`Shape 15` を押し、鏡で自分のアバターと表情を確認します。`Off` で通常形状に戻ります。

既存のボタンにつなぐ場合は、`ShapeChangeWorldContactSetup.AddController(Transform parent)` で作ったコントローラーに、押した本人のローカル Udon から `SelectMode(int mode)` を呼びます。解除は `-1` です。送信オブジェクトの状態と位置は同期せず、変形モードは対応アバターが同期します。従来の一形状用にセットアップ済みのアバターは、その形状と `Off` を受け取ります。

ClientSim ではボタンと Sender の一時作動を確認できます。実際の着用アバターの変形、表情、二人が接近した状態での個別操作と同期は PC 版 VRChat で確認します。 [VRChat Contacts](https://creators.vrchat.com/common-components/contacts/)
