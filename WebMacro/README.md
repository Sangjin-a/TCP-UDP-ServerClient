# WebMacro — 웹 클릭/타이핑 매크로 자동화 도구

Playwright 기반 웹 자동화 매크로 실행기입니다.  
JSON 설정 파일에 액션을 정의하면 자동으로 브라우저를 조작합니다.

## 설치

```bash
cd WebMacro
bash setup.sh
```

## 사용법

```bash
# 기본 실행
python3 macro_runner.py examples/sample_macro.json

# 헤드리스 모드 (창 없이)
python3 macro_runner.py examples/sample_macro.json --headless

# 느린 동작 (디버깅용, 각 액션 500ms 지연)
python3 macro_runner.py examples/sample_macro.json --slow-mo 500

# Firefox 사용
python3 macro_runner.py examples/sample_macro.json --browser firefox
```

## JSON 파일 구조

```json
{
  "name": "매크로 이름",
  "settings": {
    "headless": false,
    "slow_mo": 200,
    "browser": "chromium",
    "viewport": { "width": 1280, "height": 720 }
  },
  "steps": [
    { "action": "navigate", "url": "https://example.com" },
    { "action": "click",    "selector": "#login-btn" },
    { "action": "type",     "selector": "#username", "text": "user", "delay": 80 },
    { "action": "press",    "key": "Enter" },
    { "action": "screenshot", "path": "result.png" }
  ]
}
```

## 지원 액션 목록

| 액션 | 설명 | 주요 파라미터 |
|------|------|--------------|
| `navigate` | URL 이동 | `url`, `wait_until` |
| `click` | 요소 클릭 | `selector`, `button`, `double` |
| `type` | 텍스트 타이핑 (글자 단위, delay 지원) | `selector`, `text`, `delay`, `clear` |
| `fill` | 텍스트 한 번에 입력 (빠름) | `selector`, `text` |
| `press` | 키보드 키 입력 | `key`, `selector` |
| `wait` | 시간/요소 대기 | `ms`, `selector`, `state` |
| `scroll` | 스크롤 | `x`, `y`, `selector` |
| `screenshot` | 화면 캡처 | `path`, `full_page` |
| `select` | 드롭다운 선택 | `selector`, `value`/`label`/`index` |
| `hover` | 마우스 올리기 | `selector` |
| `check` | 체크박스 | `selector`, `checked` |
| `eval` | JavaScript 실행 | `script` |
| `repeat` | 스텝 반복 | `times`, `steps` |

## 오류 처리

각 스텝에 `"on_error"` 옵션 추가:

```json
{ "action": "click", "selector": ".optional-btn", "on_error": "skip" }
```

| 값 | 동작 |
|----|------|
| `"raise"` (기본) | 예외 발생, 매크로 중단 |
| `"skip"` | 해당 스텝 건너뛰고 계속 |
| `"stop"` | 오류 메시지 출력 후 종료 |

## 예제 파일

| 파일 | 설명 |
|------|------|
| `examples/sample_macro.json` | 구글 검색 |
| `examples/login_macro.json` | 로그인 폼 |
| `examples/form_fill_macro.json` | 폼 자동 입력 |
| `examples/repeat_macro.json` | 반복 액션 |
