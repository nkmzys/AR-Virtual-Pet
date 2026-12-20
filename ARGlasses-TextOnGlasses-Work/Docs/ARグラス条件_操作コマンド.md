# ARグラス条件：実験者用コマンド

対象アプリ：`20261218_app_test_ar_glasses`。以下はPCのPowerShellで実行する。Beam ProとPCを同じネットワークに接続し、アプリを起動しておく。起動後はマーカーを認識して犬の位置を確認し、「調整終了」を押して黒い待機画面にする。「もう一度位置合わせ」で白い枠に戻る。位置合わせ中は文字を表示しない。

コマンドのIPアドレスは、以前確認したBeam Proの `172.16.0.138` を記載している。接続先が変わることがあるため、Beam ProのWi-Fi設定で現在のIPアドレスを確認し、異なる場合は各コマンドのアドレスを置き換える。

## 1. ログ受信を開始する

実験開始前に実行し、実験中はPowerShellを開いたままにする。Python 3が必要。

```powershell
powershell -ExecutionPolicy Bypass -File 'C:\Users\yasun\unity\AR Pets\AR-Virtual-Pet-experiment1-base\Tools\Experiment1\Receive-ExperimentLogs.ps1' -TargetAddress '172.16.0.138'
```

ログは `C:\Users\yasun\unity\AR Pets\AR-Virtual-Pet-experiment1-base\Logs\Experiment1PC` に保存される。受信を終了するときは、このPowerShellで `Ctrl + C` を押す。

## 2. 通知を送る

ログ受信用とは別のPowerShellを開いて実行する。初回はBeam Proの黒い画面から疑似通知画面に切り替わる。

```powershell
powershell -ExecutionPolicy Bypass -File 'C:\Users\yasun\unity\AR Pets\AR-Virtual-Pet-experiment1-base\Tools\Experiment1\Send-Notification.ps1' -TargetAddress '172.16.0.138'
```

`QUEUED SHOW_NOTIFICATION` はコマンドが受け付けられたことを示す。実際に通知画面が表示されたかはBeam Proで確認する。アプリを開いた後に同じコマンドを送ると、既存の提案表示処理が実行される。

「アプリを開く」後に歯車の「設定」を押すと、文字サイズ（10〜100％、初期50％）、文字位置X・Y・Z、犬のライト（0〜5、初期3）を調整できる。文字のサイズ・位置は現在表示中の場面に個別に適用される。初期位置は提案 `(0.00, 0.25, 0.03)`、実施中 `(0.00, 0.29, 0.03)`、完了後 `(0.00, 0.29, 0.02)`、今回は行わない場合 `(0.00, 0.24, 0.04)`（単位m）。「初期値に戻す」は現在の場面の位置・サイズと犬のライトを初期値に戻す。設定値はアプリ起動中のみ保持される。通知画面が現れた際には端末の振動を要求する。振動の有無は端末の機能・設定による。

マーカーを一度認識すると犬の配置位置を固定し、画像マーカーの検出を停止する。アプリ画面で位置を変更するには「設定」→「犬の位置を再調整」を押し、白い枠で再認識してから「調整終了」を押す。位置合わせ後は元のアプリ画面へ戻る。設定画面を開いている間、健康行動の選択ボタンは表示・操作されない。実空間に対する安定性はAR端末の位置追跡にも依存するため、実機で確認する。

「完了」または「今回は行わない」の後、従来の終了表示時間（23秒）に加えて約3秒待ってから黒い待機画面に戻り、次の通知を受け付ける。これはアニメーション終了の直接検知ではなく、既存のタイマーを区切りにした復帰。自動復帰は `experiment_auto_reset` としてログに記録される。

## 3. 次の参加者用にリセットする

```powershell
powershell -ExecutionPolicy Bypass -File 'C:\Users\yasun\unity\AR Pets\AR-Virtual-Pet-experiment1-base\Tools\Experiment1\Send-Notification.ps1' -TargetAddress '172.16.0.138' -Command RESET_EXPERIMENT
```

黒い通知待機画面に戻る。マーカーの認識位置は保持される。アプリを終了せずリセットすると同じセッションIDになるため、参加者とログの対応を実験者が記録する。

## 通信できない場合

`TCP connection timed out` が出たら、Beam Proの現在のIPアドレス、PCとBeam Proのネットワーク接続、アプリが起動中かを確認する。通知・リセットはTCP 5055、ログ受信はTCP 5056を使う。
