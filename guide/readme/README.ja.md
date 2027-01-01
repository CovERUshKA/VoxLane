[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · [Español](README.es.md) · [Français](README.fr.md) · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · **日本語** · [한국어](README.ko.md)

# VoxLane

Android スマートフォンを Windows のマイクとして使いながら、スマートフォンに接続したヘッドホンで PC のゲーム音を聴けます。音声はローカルネットワーク内で同時に双方向に流れます。すべての機能を無料で利用でき、アカウント登録やサブスクリプションは不要です。

Windows 版、Android 版、ウェブサイトはシステムの言語に合わせて表示されます。日本語、英語、ロシア語、ウクライナ語、ドイツ語、フランス語、スペイン語、ポルトガル語（ブラジル）、韓国語、簡体字中国語から手動で選ぶこともできます。

[公式サイト](https://coverushka.github.io/VoxLane/?lang=ja) · [最新リリース](https://github.com/CovERUshKA/VoxLane/releases/latest) · [公開 API](../../SDK/README.md) · [ビルド手順](../Build.md)

<img src="../../docs/assets/screens/ja/windows.png" width="72%" alt="Windows 版のマイク調整とステレオ音声の送信設定"> <img src="../../docs/assets/screens/ja/android.png" width="23%" alt="Android 版の接続画面とマイクの選択欄">

**外観。** アプリやサイトの上部でテーマを選べます。モニターはシステム設定に従い、太陽はライト、月はダークに切り替えます。設定は各アプリとブラウザに個別に保存されます。 Android では上部のテーマアイコンをタップするか、更新の近くにあるテーマ設定を開きます。

## ダウンロード

| 対象 | ファイル |
| --- | --- |
| Windows 10 / 11 x64 | [インストーラー (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) または [ポータブル版 (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe)。どちらにも .NET、Android 用 APK、マイク用のオーディオ効果が含まれます。 |
| Android 8 以降 | [APK をダウンロード](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| 開発者向け | [SharedMic SDK とサンプル](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Windows 版のインストール**　`VoxLane-Setup.exe` を実行し、インストール先のフォルダーを選んでウィザードの指示に従います。ポータブル版は `VoxLane.exe` を直接起動してください。

Windows 版にはデジタル署名がありません。PowerShell で `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` を実行し、表示される SHA-256 を[リリースのチェックサム一覧](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt)と照合してください。MSI でインストールした場合は、VoxLane のアプリ内更新機能を使ってください。CI で自動ビルドした APK の署名には一時的な鍵が使われます。

## バージョン 1.1 以降のアップデート

1.0 をお使いの場合は、[リリースページ](https://github.com/CovERUshKA/VoxLane/releases/latest)から Windows 版と Android 版の最新版 をダウンロードし、両方を手動でインストールしてください。

以降は各アプリが起動から 15 秒後と、アプリを開いている間は 6 時間ごとに更新を確認します。PC では **アップデート** をクリックし、Android では **VoxLane** の下のバージョン番号をタップします。ここで自動確認をオフにしたり、手動で更新を確認してダウンロードしたりできます。インストールの前にスマートフォンと PC の接続を解除し、それぞれの端末でインストールを承認してください。

## 初めて接続する

1. PC で VoxLane を起動し、スマートフォンを同じ信頼できるネットワークに接続します。PC は有線 LAN でも構いません。Windows ファイアウォールの確認画面が表示されたら、プライベートネットワークでのみ許可します。
2. PC の **ゲームのマイク** で、MixDeckMic v2 を適用した入力の **APO** 項目を選びます。効果を追加するには **APO 設定 → マイクの選択と APO の管理** を開きます。ゲームにも同じ録音デバイスを指定します。VB-CABLE を導入済みで、スマートフォンの声だけを送りたい場合は、両方で **CABLE Output** を選べます。
3. ヘッドホンを Android に接続します。ステレオで聴くには、**マイク** で **スマートフォン** を選びます。PC の音を聴く場合は、接続前に Android で **Windows の音声** をオンにします。
4. Android 版の[接続画面](../../docs/assets/screens/ja/pairing.png)で **QR コードをスキャン** をタップします。自分の PC の VoxLane に表示されているコードを読み取り、**接続** をタップしてマイクの使用を許可します。スクリーンショットのコードは表示例です。
5. PC の **Windows の音声** でゲームの再生先を選び、スイッチをオンにします。その出力で再生される音は通知音を含めてすべてスマートフォンに転送され、PC 側でも再生されます。

PC のスピーカーの音をマイクが拾ってハウリングすることがあります。ヘッドホンを使ってください。Bluetooth ヘッドセットのマイクを使うには、Android 12 以降、対応する機器、付近のデバイスへのアクセス許可が必要です。音質と遅延は Android の音声経路によって変わります。

音声の通信には TLS を使います。アプリで読み取る QR コードには PC の証明書を照合するための情報が含まれます。6 桁の PIN の手入力ではこの照合ができません。接続用 QR コード、PIN、IP アドレスは公開せず、ルーターのポート転送も設定しないでください。

## Android からワンタップで接続する（任意、1.3.0）

1. スマートフォンとの接続を切り、Windows 版 VoxLane の「設定」で「Windows へのサインイン時に起動」と「タスクトレイに最小化」をオンにします。「クイック接続」で「QR コードを作成」を選び、専用のコードを発行します。
2. Android 版の「QR コードをスキャン」でこのコードを読み取り、「PC を記憶」をタップします。Galaxy Buds で聴くには、PC でゲームの音声出力先を選び、PC 側の設定で保存したスマートフォンに対して「Windows の音声を送信」をオンにします。Android 側でも「Windows の音声」をオンにします。
3. 初回は「接続」をタップして必要な権限を許可し、いったん切断します。「クイック設定に追加」（Android 13 以降）をタップするか、クイック設定を編集して VoxLane を追加します。タイルをタップすると接続し、もう一度タップすると切断します。求められたらスマートフォンのロックを解除してください。

コードは他の人に見せないでください。PC の IP アドレスが変わったら、PC の設定にあるコードをもう一度読み取ります。アクセスを無効にするには同じ画面で「アクセスを取り消す」を選びます。アプリを終了するにはタスクトレイのアイコンを右クリックし、「終了」を選びます。

## MixDeck と一緒に使う

VoxLane と [MixDeck 1.3 以降](https://github.com/CovERUshKA/MixDeck/releases/latest)は個別にインストールできます。入力を共有する前に、共有に対応していない旧版の MixDeck を終了します。適用済みの v2 の効果はそのまま使えます。同じ Windows アカウント、同じセッション、同じ権限で両方を起動します。通常は管理者権限は不要です。

MixDeck で **マイク送信** と **自動ダッキング** をオンにします。声の検出には、VoxLane の **ゲイン** と **ノイズゲート** を通した後、MixDeck の **再生中の声の音量** で調整する前の信号を使います。声のしきい値と音楽の減衰量は MixDeck で設定します。スマートフォンから声が送られていないときは、元のマイクの音に反応する場合があります。手元で聴く音楽の音量は個別に調整できます。

**入力全体をミュートするには、ゲーム側でマイクをオフにします。** **Ctrl+Alt+M** で切り替わるのはスマートフォンの音声だけです。ほかの音源は引き続き相手に聞こえることがあります。元のマイクをミックスから外していても、スマートフォンをミュートまたは切断すると元のマイクが再び有効になります。

## 複数のアプリで同じ効果を共有する

同じ Windows セッション内で最大 16 のローカル音源を扱えます。通信には現在のユーザー専用の名前付きパイプを使います。VoxLane と MixDeck のどちらからでも補助プロセスを自動起動でき、最後の音源が切断されると終了します。

SDK から PCM 音声を送信し、状態や信号レベルを取得できます。クライアントにマイクの生音声は渡されません。

- [クイックスタート、NuGet パッケージ、C#](../../SDK/README.md)
- [Python の例](../../SDK/samples/python/tone.py) · [通信仕様](../../SDK/PROTOCOL.md) · [SDK の MIT ライセンス](../../SDK/LICENSE)

APO にはシステム効果が有効な対応録音デバイスが必要です。ドライバーがすでに効果のスロットを使用している場合、セットアップは他社の効果を上書きしません。未処理の音声を取得するモードや一部の排他モードでは、効果が適用されないことがあります。

APO の変更には別途管理者の承認が必要で、Windows Audio サービスが再起動します。アプリを削除しても共有の効果は残ります。どのアプリでも使わなくなったときだけ、APO 設定から削除してください。

## 関連資料

[トラブルシューティング](../Setup.md) · [セキュリティとプライバシー](../../SECURITY.md) · [ビルドとテスト](../Build.md) · [使用コンポーネント](../../THIRD_PARTY_NOTICES.md) · [変更履歴](../../CHANGELOG.md)
