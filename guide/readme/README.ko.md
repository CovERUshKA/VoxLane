[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · [Español](README.es.md) · [Français](README.fr.md) · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md) · **한국어**

# VoxLane

Android 휴대폰을 Windows 마이크로 쓰면서 휴대폰에 연결한 이어폰으로 PC 게임 소리를 들을 수 있습니다. 같은 로컬 네트워크에서 두 방향의 소리가 동시에 전송됩니다. 가입이나 구독 없이 모든 기능을 무료로 사용할 수 있습니다.

Windows 앱, Android 앱, 웹사이트는 시스템 언어를 따릅니다. 한국어, 영어, 러시아어, 우크라이나어, 독일어, 프랑스어, 스페인어, 브라질 포르투갈어, 일본어, 중국어 간체 중에서 직접 선택할 수도 있습니다.

[웹사이트](https://coverushka.github.io/VoxLane/?lang=ko) · [최신 릴리스](https://github.com/CovERUshKA/VoxLane/releases/latest) · [공개 API](../../SDK/README.md) · [빌드 안내](../Build.md)

<img src="../../docs/assets/screens/ko/windows.png" width="72%" alt="Windows 마이크 조절 및 스테레오 오디오 전송 설정"> <img src="../../docs/assets/screens/ko/android.png" width="23%" alt="Android 마이크 제어 및 PC 오디오 수신 화면">

**화면 테마.** 앱이나 사이트 상단에서 테마를 선택할 수 있습니다. 모니터는 시스템 설정, 해는 라이트 모드, 달은 다크 모드입니다. 앱과 브라우저는 각각 선택한 테마를 기억합니다. Android에서는 상단의 테마 아이콘을 누르거나 업데이트 옆의 테마 설정을 여세요.

## 다운로드

| 대상 | 파일 |
| --- | --- |
| Windows 10/11 x64 | [설치 파일 (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) 또는 [무설치 버전 (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe)를 선택하세요. 둘 다 .NET, Android 설치용 APK, 마이크 오디오 효과를 포함합니다. |
| Android 8 이상 | [APK 다운로드](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| 개발자 | [SharedMic SDK 및 예제](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Windows 설치**　`VoxLane-Setup.exe`를 실행하고 설치 폴더를 선택한 후 마법사의 안내를 따르세요. 무설치 버전은 `VoxLane.exe`를 바로 실행하세요.

Windows용 파일에는 디지털 서명이 없습니다. PowerShell에서 `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` 명령으로 확인한 SHA-256을 [릴리스 체크섬 목록](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt)과 대조하세요. MSI로 VoxLane을 설치했다면 앱에서 업데이트하세요. CI에서 자동으로 빌드한 Android 앱은 임시 키로 서명됩니다.

## 버전 1.1부터 앱 업데이트하기

1.0을 사용 중이라면 [릴리스 페이지](https://github.com/CovERUshKA/VoxLane/releases/latest)에서 Windows용과 Android용 최신 버전을 내려받아 두 앱을 모두 수동으로 설치하세요.

이후 각 앱은 실행 15초 후에 업데이트를 확인하고, 앱이 열려 있는 동안 6시간마다 다시 확인합니다. PC에서는 **업데이트**를 클릭하고 Android에서는 **VoxLane** 아래의 버전 번호를 누르세요. 여기에서 자동 확인을 끄거나 직접 업데이트를 확인하고 다운로드할 수 있습니다. 설치하기 전에 휴대폰과 PC의 연결을 끊고 각 기기에서 설치를 승인하세요.

## 처음 연결하기

1. PC에서 VoxLane을 열고 휴대폰을 PC와 같은 신뢰할 수 있는 네트워크에 연결하세요. PC는 유선으로 연결해도 됩니다. Windows 방화벽에서 권한을 요청하면 개인 네트워크에서만 허용하세요.
2. PC의 **게임 마이크** 목록에서 MixDeckMic v2 효과가 적용된 입력 장치의 **APO** 항목을 선택하세요. 효과를 추가하려면 **APO 설정 → 마이크 선택 및 APO 관리**를 여세요. 게임에서도 같은 녹음 장치를 선택하세요. VB-CABLE이 이미 설치되어 있고 휴대폰 소리만 전송하려면 양쪽에서 **CABLE Output**을 선택해도 됩니다.
3. 이어폰을 휴대폰에 연결하세요. 스테레오로 들으려면 **마이크**에서 **휴대폰**을 선택하세요. PC 소리를 받으려면 연결 전에 Android 앱에서 **Windows 오디오**를 켜세요.
4. Android 앱의 [연결 화면](../../docs/assets/screens/ko/pairing.png)에서 **QR 코드 스캔**을 누르세요. 내 PC의 VoxLane에 표시된 현재 코드를 스캔하고 **연결**을 누른 뒤 마이크 권한을 허용하세요. 스크린샷에 있는 코드는 예시입니다.
5. PC의 **Windows 소리**에서 게임 소리가 나오는 출력 장치를 선택하고 스위치를 켜세요. 알림을 포함해 해당 장치의 모든 소리가 휴대폰으로 전송됩니다. 원래 장치에서도 계속 소리가 납니다.

PC 스피커 소리가 휴대폰 마이크에 들어가면 소리가 울릴 수 있으니 이어폰을 사용하세요.

Android 12 이상에서 연결 전이나 연결 중에 **휴대폰** 또는 **Bluetooth**를 선택하세요. 주변 기기 접근을 허용하고 헤드셋 통화를 켜세요. 헤드셋이 끊기면 PC 연결과 음소거 상태를 유지하면서 휴대폰 마이크와 스피커로 전환합니다. 휴대폰을 직접 선택하지 않았다면 헤드셋을 다시 연결할 때 Bluetooth로 돌아갑니다. 스테레오로 들으려면 휴대폰 마이크를 사용하세요.

오디오는 TLS를 통해 전송됩니다. 앱에서 스캔하는 QR 코드에는 PC 인증서를 확인하는 정보가 들어 있습니다. 6자리 PIN을 직접 입력하면 이 확인 절차를 사용할 수 없습니다. 연결용 QR 코드, PIN, IP 주소를 공개하지 마세요. 공유기에 포트 포워딩을 설정할 필요도 없습니다.

## Android 빠른 설정에서 한 번에 연결하기 (선택 사항, 1.3.0)

1. 휴대폰 연결을 끊고 Windows용 VoxLane의 **설정**에서 **Windows 로그인 시 시작**과 **시스템 트레이로 최소화**를 켜세요. **빠른 연결**에서 **QR 코드 만들기**를 눌러 전용 코드를 만드세요.
2. Android용 VoxLane에서 **QR 코드 스캔**으로 이 코드를 읽고 **PC 저장**을 누르세요. Galaxy Buds로 들으려면 PC에서 게임 소리가 나오는 출력을 선택하고 PC 설정에서 저장된 휴대폰에 대해 **Windows 소리 전송**을 켠 다음 Android에서 **Windows 오디오**를 켜세요.
3. 처음에는 **연결**을 눌러 권한을 허용하고 연결을 끊으세요. **빠른 설정에 추가**(Android 13 이상)를 누르거나 빠른 설정 패널을 편집해 VoxLane을 추가하세요. 타일을 누르면 연결되고 다시 누르면 연결이 끊깁니다. 잠금 해제를 요청하면 휴대폰 잠금을 해제하세요.

코드를 다른 사람에게 보여 주지 마세요. PC의 IP 주소가 바뀌면 PC 설정의 코드를 다시 스캔하세요. 같은 화면에서 **접근 권한 취소**를 선택할 수 있습니다. 앱을 종료하려면 트레이 아이콘을 마우스 오른쪽 버튼으로 클릭하고 **종료**를 선택하세요.

## MixDeck과 함께 사용하기

VoxLane과 [MixDeck 1.3 이상](https://github.com/CovERUshKA/MixDeck/releases/latest)은 따로 설치할 수 있습니다. 입력을 공유하기 전에 공유 기능이 없는 이전 버전의 MixDeck을 종료하세요. 이미 연결한 v2 효과는 그대로 두세요. 같은 Windows 계정과 세션에서 두 앱을 같은 권한으로 실행하세요. 가급적 관리자 권한 없이 실행하는 것이 좋습니다.

MixDeck에서 **마이크 전송**과 **자동 더킹**을 켜세요. 음성 감지에는 VoxLane의 **게인**과 **노이즈 게이트** 처리를 거친 뒤 MixDeck의 **재생 중 목소리** 조절을 적용하기 전의 신호를 사용합니다. 목소리를 감지할 기준과 음악 음량을 얼마나 줄일지는 MixDeck에서 설정하세요. 휴대폰에서 음성을 보내지 않을 때는 기존 마이크 신호에 반응할 수도 있습니다. 내 이어폰에서 들리는 음악의 음량은 따로 조절할 수 있습니다.

**입력 전체를 음소거하려면 게임에서 마이크를 끄세요.** **Ctrl+Alt+M**은 휴대폰 음성만 켜고 끕니다. 다른 소리는 상대방에게 계속 들릴 수 있습니다. VoxLane에서 기존 마이크를 제외했더라도 휴대폰 마이크를 음소거하거나 연결을 끊으면 기존 마이크 소리가 다시 들어옵니다.

## 여러 앱에서 오디오 효과 공유하기

같은 Windows 세션에서 최대 16개의 로컬 음원을 연결할 수 있습니다. 현재 사용자 전용 명명된 파이프를 통해 소리를 전송합니다. VoxLane과 MixDeck 중 어느 쪽이든 보조 프로세스를 자동으로 시작할 수 있으며, 마지막 음원의 연결이 끊기면 프로세스가 종료됩니다.

SDK로 PCM 오디오를 보내고 상태와 신호 레벨을 확인할 수 있습니다. 클라이언트에는 마이크의 원본 오디오가 제공되지 않습니다.

- [빠른 시작, NuGet 패키지, C#](../../SDK/README.md)
- [Python 예제](../../SDK/samples/python/tone.py) · [통신 규격](../../SDK/PROTOCOL.md) · [SDK의 MIT 라이선스](../../SDK/LICENSE)

APO를 사용하려면 호환되는 녹음 장치가 활성화되어 있고 시스템 효과가 켜져 있어야 합니다. 드라이버가 효과 슬롯을 이미 사용 중이면 설치 프로그램은 기존 타사 효과를 덮어쓰지 않습니다. 원본 오디오를 직접 캡처하는 모드나 일부 단독 모드에서는 효과가 적용되지 않을 수 있습니다.

APO를 변경하려면 별도의 관리자 승인이 필요하며 Windows Audio 서비스가 다시 시작됩니다. 앱을 제거해도 공유 효과는 남습니다. 다른 앱에서도 더 이상 사용하지 않을 때만 APO 설정에서 제거하세요.

## 추가 자료

[문제 해결](../Setup.md) · [보안 및 개인정보 보호](../../SECURITY.md) · [빌드 및 테스트](../Build.md) · [구성 요소 고지](../../THIRD_PARTY_NOTICES.md) · [변경 이력](../../CHANGELOG.md)
