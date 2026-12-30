# NocturneShader

VRChat アバター（PC 用）の軽量シェーダーです。前髪・手・服などの影を、動きに合わせてリアルタイムで落とします。lilToon のアバターは、ボタン 1 つで移行できます。**プレアルファ版（Pre-Alpha）です。** まだ作っている途中で、更新で見た目や設定の項目が大きく変わることがあります。

## 免責事項
**作者（HoujiSayu）は、NocturneShader について一切の責任を負いません。すべて自己責任で使ってください。**

- 現状のまま、無保証で提供します。正しく動くこと、特定の目的に合うこと、不具合がないことを保証しません
- NocturneShader に起因または関連して生じた、いかなる損害・トラブルについても責任を負いません。アバター・プロジェクト・データの破損や消失、アップロードの失敗、VRChat アカウントへの影響、第三者とのトラブルなどを含みます
- 修正・更新・問い合わせへの対応を約束しません。予告なく内容を変えたり、公開をやめたりすることがあります
- 使う前に、必ずプロジェクトのバックアップを取ってください

ダウンロードまたは使用した時点で、これらに同意したものとみなします。

*This software is provided "AS IS", without warranty of any kind. The author accepts no liability for any damages arising from its use.*

## AI の使用について
NocturneShader は、AI（Anthropic の Claude）を使って開発しています。プログラムと説明書の大部分は AI が書き、作者（HoujiSayu）が方針を決めて、見た目を確認しています。画像生成 AI で作った素材は含みません。

## ALCOM での入れ方
1. ALCOM の「パッケージ」→「リポジトリを追加」に、次の 2 つの URL を入れます（登録済みの物は不要です）
   - NocturneShader: `https://raw.githubusercontent.com/HoujiSayu/NocturneShader/main/vpm/index.json`
   - Modular Avatar（いっしょに必要です）: `https://vpm.nadena.dev/vpm.json`
2. プロジェクトのパッケージ一覧で「HS-Lab NocturneShader」を追加します

unitypackage で入れたことがあるプロジェクトでは、先に `Assets/HS-Lab/NocturneShade`（または `NocturneShader`）フォルダを消してください。両方あるとエラーになります。マテリアルの設定は残ります。

## 使い方・制約
[パッケージの説明書](jp.houjisayu.hs-lab.ns/README.md) を見てください。更新内容は [変更履歴](jp.houjisayu.hs-lab.ns/CHANGELOG.md) にあります。

## ライセンス
zlib ライセンス（[LICENSE](LICENSE)）です。

次のものを同梱しています。それぞれのライセンスに従います。
- [VRC Light Volumes](https://github.com/REDSIM/VRCLightVolumes)（RED_SIM、MIT）
- [LTCGI](https://github.com/PiMaker/ltcgi)（\_pi\_、MIT ほか）
