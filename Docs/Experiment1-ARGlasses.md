# 実験① ARグラス条件

## 作業先

- Branch: `experiment1-ar-glasses`（experiment1-base系）
- Worktree: `AR-Virtual-Pet-experiment1-base`。フォルダ名は変更していない。
- Scene: `Assets/Experiment/Scenes/Experiment1ARGlasses.unity`
- Unity: 6000.4.3f1 / XREAL Unity SDK: 3.1.0
- Beam Pro + XREAL Air 2 Ultra向け。SDKのローカルtarball参照を維持する。

## 再利用したもの

- Experiment1Textシーンを複製し、文章・改行・ボタン文言・ボタンRectTransformを継承。
- 共通のInterventionController、NotificationReceiver、NotificationCommandRouter、ExperimentLogger、ExperimentLogRelayは変更しない。
- `experiment1-mobile-ar` からHealthBehaviorAnimationControllerとExperimentInterventionDogBridgeを再利用。元ブランチは変更しない。
- 既存のPomeranian prefab、Animator Controller、Animation Clipを参照。モデル・骨格・アニメーション資産は変更しない。
- DogMarkerReferenceImageLibrary内の `dog_pome_marker`（登録寸法10cm角）を使用。実際の印刷寸法と一致させること。

## 状態と時間

| 状態 | 犬 | グラスの文章 | Beam Proのボタン |
|---|---|---|---|
| 初回Waiting | my_pome_idle | 通知を待っています。 | なし |
| Prompt | my_pome_walk_request | テキスト条件の通知文 | 実施する／今回は行わない |
| Exercise | my_pome_happy | テキスト条件の運動案内 | 完了 |
| Finish（完了） | my_pome_very_happy | PCの作業に戻ってください。 | なし |
| Finish（辞退） | my_pome_sleepy | 同上 | なし |
| 復帰後Waiting | my_pome_1 | 通知を待っています。 | なし |

両FinishはモバイルAR条件と同じ23秒。テキスト条件の3秒との差は既存条件由来で、今回承認された差である。

## マーカーと空間配置

XREALのAR Foundation画像追跡を使う。モバイル条件の簡易カメラ検出は空間座標を得ないため流用しない。

GlassesMarkerPlacementは指定マーカーのTrackingを連続3回、位置差3cm以内で取得して配置する。
一度配置した後は連続Tracking中の更新を反映しない。Limited/Noneまたはremovedを経た再認識で再配置する。
犬とパネルのルートはXR Originの子であり、カメラの子ではない。犬の向きは配置時に水平面内でユーザ側へ向け、その後は固定する。
消失時は非表示にしない。再配置時も犬のGameObject、Animator、実験状態を再生成しない。
初回認識前はRendererとCanvasのみを隠し、アニメーション側は動作を継続する。

実験者は通知送信前に初回マーカー認識を済ませる。認識前の通知を拒否・延期する処理は追加していない。
認識前に送信すると通信・状態遷移・ログは進むがグラスのパネルは見えない。これは実験の事前確認で防ぐ。

## 表示と操作

- Glasses Foot Panel / GlassesTextPresenter: 犬基準の位置、高さ、ユーザ側への距離、パネル寸法、文字サイズ、metersPerPixelをInspectorで変更可能。
- 足元パネルは位置を犬に対して固定し、読みやすいよう回転のみカメラへ向ける。犬は頭に追従しない。
- AndroidではGlassesPhoneControlsがActivity上に既存と同じ3つの操作ボタンを作る。タップはキューを経てUnityのメインスレッドで共通Controllerへ渡す。
- Androidネイティブ部品で表示するためUnity UIとピクセル単位の外観一致は保証しない。文言・操作・基準位置寸法を引き継ぐ。フォント、端末解像度、システム領域、回転による差は実機確認する。
- XREAL描画とActivity UIの表示分離は実機未検証。Beam Pro上でボタンが押せ、グラスへボタンが重複表示されないことを確認する。
- 旧健康データ入力UIはこのシーンで自動生成しない。

## 通知とログ

送信は既存 `Tools/Experiment1/Send-Notification.ps1 -TargetAddress <Beam Pro IP>` を使う（TCP 5055）。
ログ転送は既存の受信ツールを使う（TCP 5056）。両端末を同一LANに接続し、アプリを前面に置く。
端末CSVは `Application.persistentDataPath/Experiment1/Logs` 以下、`timestamp,event` の2列。
PC転送には `condition=Experiment1ARGlasses`、session_id、device_id、sequence等が含まれる。
通知、参加、辞退、完了、終了表示、待機復帰の既存イベントを維持。マーカー認識イベントや追加の列は導入しない。
`prompt_shown` 等はUI状態反映の時刻であり、グラスの描画完了や参加者の視認時刻ではない。複数UIから重複記録しない。

## Editorでの確認

Tools > Experiment 1 > AR Glasses > Verify Editor Flow を実行する。
専用シーンを開いてPlayし、実TCP、既存ボタンのコールバック、両経路23秒、犬の状態、テキスト一致、CSVの順序、配置・消失・再認識を検証する。
マーカー検証は追跡観測値を注入したロジック検証であり、実画像による認識検証ではない。
結果: `Library/ExperimentARGlasses-result.txt`。他条件のPlayは停止する（同じTCPポートを使う）。
既存XREAL SDKはWindows Editorで `DllNotFoundException: XREALXRPlugin` を出すことがある。検証PASSとConsole無エラーは区別する。

## 実機で必須の確認

1. Android APKのビルド、INTERNET権限、XREAL起動・6DoF追跡。
2. 登録画像を実寸で印刷し、初回認識、消失後保持、再認識による再配置。
3. 頭を動かしても犬が追従しないこと。トラッキング復旧・再センタリング時の空間保持。
4. パネルが犬を隠さず、光学透過グラスで文章を読めること。黒い背景は実物を遮蔽しないため照明環境で調整する。
5. Beam Proだけに操作ボタンが出ることと、タップから両経路が動くこと。
6. 23秒の反応、復帰後my_pome_1、再通知、LAN通知とPCログの条件識別。

実機確認前に「実機動作確認済み」とは扱わない。

## Android APKの作成

Unityでこのworktreeを開き、Tools > Experiment 1 > AR Glasses > Build Android APK を実行する。
専用シーンだけをビルドし、一時的にアプリ名を `Experiment1 AR Glasses`、IDを `jp.arpet.experiment1.arglasses` にする。
終了時には元のPlayerSettingsのアプリ名・IDを復元するため、同じ設定で再ビルドするときもこの専用メニューを使う。
出力: `Builds/Android/Experiment1ARGlasses/Experiment1ARGlasses.apk`。
結果: 同フォルダの `build-result.txt`。

コマンドラインではUnityを閉じ、worktreeのルートから実行する。

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe' -batchmode -quit -buildTarget Android -projectPath "$PWD" -executeMethod ExperimentARGlassesBuild.PrepareAndBuild -logFile "$PWD\Logs\ARGlasses-android.log"
```

EditorではGameビューのDisplay 1がグラス表示、Display 2がBeam Proのボタン配置プレビュー。
初回マーカー認識前はグラス表示が空になる。実画像追跡はWindows Editorでは確認できないため、自動検証は配置観測値を注入している。
AndroidではこのUnity操作Canvasを無効にし、Activity上のネイティブ操作UIを使う。

## 検証記録（2026-11-07）

- Unity Editorで実TCP通知、既存ボタンのコールバック、参加・辞退の両経路、各23秒のFinish、6種類の犬の状態を検証してPASS。
- 登録マーカー名による観測値注入で、初回配置、連続認識中の位置固定、消失後の保持、再認識時の再配置、頭部カメラからの独立、アニメーション状態を保った再配置を検証してPASS。
- テキスト条件の文章・改行との一致、CSVの13イベント順序、日時のパース、停止後のファイルクローズを検証してPASS。
- Android ARM64 / IL2CPPビルド: Succeeded、エラー0、警告22。既存スクリプトの非推奨APIやSDK／シェーダー等の警告は残っている。
- 完成APKをaaptで確認し、ID `jp.arpet.experiment1.arglasses`、表示名 `Experiment1 AR Glasses`、`arm64-v8a`、`android.permission.INTERNET`を確認。
- Windows EditorのXREALXRPlugin未検出例外は残る。SDKは変更していない。
- USB接続端末なし。インストール、実画像認識、実機6DoF、グラスと端末の表示分離、ネイティブボタンのタップ、実機での読みやすさ・PCログ受信は未検証。

最終の通常描画Windows Editor検証（StandaloneWindows64）はPASS。描画キャプチャで犬の脚とパネルの重なりを確認し、パネル相対高さの初期値を -0.22m に調整後、再検証もPASS。
キャプチャは `Library/ExperimentARGlasses-prompt.png`。これはマーカー観測値を注入したEditor画像であり、グラス越しの実写ではない。
相対高さはマーカーの設置面に応じてInspectorで調整する。床面上のマーカーでは特に、パネルを床面より上へ調整して実機の視線位置から重なりを確認すること。
AndroidターゲットのEditor再検証は結果出力前に終了したためPASSには数えていない。Androidの検証範囲はAPKビルドまでである。

## 犬のサイズ（2026-11-13）
参考 `20260625_dog_pome_health_behavior/Assets/Dog_Pomeranian/Scene/Dog_Pomeranian.unity` は、マーカー配置後にアニメーション対象の外側の `DogRoot` を一律0.33倍にする。
今回も `Dog And Text Placement Root/Dog Size Root/Pomeranian` の `Dog Size Root` を0.33倍にし、犬本体の初期スケールは1にする。犬本体のアニメーションがTransformを書き換えても外側の縮小率を保持する。文字パネルの縮尺・位置は変更しない。
モデルFBXのSHA256は参考プロジェクトと一致し、両方のインポート設定はglobalScale=1、useFileScale=0。マーカー登録寸法も双方0.1m四方。実機での見た目は再インストール後に確認が必要。
サイズ修正後のEditor検証はPASS（各状態で外側の0.33倍を確認、既存の通知・参加・辞退・CSV検証を含む）。Android APK再ビルドはSucceeded、errors=0、warnings=18。端末への更新インストールと実機のサイズ比較は未実施。

2026-11-24: マーカー認識前の白い四隅のガイド枠を参考プロジェクトから復元。認識後に非表示にし、待機・認識ログを追加。AndroidビルドSucceeded、errors=0、warnings=22。配布用コピーは20261124_Experiment1ARGlasses_Guide.apk。端末未接続のため、起動停止の有無・実機ガイド表示・マーカー認識は未検証。

2026-11-24 x1: Beam ProのAndroidネイティブUIに文章用TextViewとScrollViewを追加。既存の4状態の文章をGlassesTextPresenterからシーン設定時にコピーし、既存ボタンより上に表示する。Editorプレビューにも文章を復元。初回ネイティブUI作成時は最新の状態を使う。Editor検証で各状態のスマホ文章一致・通知・操作・6種類の犬の状態・CSVを確認してPASS。Androidネイティブ実機表示は未検証。APKの表示名と出力ファイル名は20261124_Experiment1_ARGlasses_x1。アプリIDはjp.arpet.experiment1.arglassesを継続。

2026-11-24 実機確認: インストール済みAPKを回収すると旧表示名Experiment1 AR Glassesだった。最新版Experiment1_ARGlasses_x1.apkをadb install -rで直接更新し、起動成功。アプリ表示名はExperiment1_ARGlasses_x1。Unity Activityへ文章が追加されたログ、UIAutomatorの通知を待っています。と実画面スクリーンショットを確認。端末スリープ解除後の画像はPC一時フォルダARGlasses-x1-phone-visible.png。グラス未接続での本体表示を確認したもので、グラス同時接続状態は引き続き未検証。SDK FakeActivityはグラス側に使われるため、そこへUIを移す案は採用せず、UnityPlayer.currentActivityを継続。AndroidビルドSucceeded、errors=0、warnings=22。
