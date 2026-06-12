#!/usr/bin/env python3
"""
Web Macro Runner - Playwright 기반 웹 클릭/타이핑 자동화 도구
사용법: python macro_runner.py <macro.json> [옵션]
"""

import json
import sys
import time
import argparse
import os
from pathlib import Path
from typing import Any

from playwright.sync_api import sync_playwright, Page, Browser, BrowserContext


# ── 액션 핸들러 ──────────────────────────────────────────────────────────────

def action_navigate(page: Page, step: dict) -> None:
    url = step["url"]
    wait_until = step.get("wait_until", "load")
    timeout = step.get("timeout", 30000)
    print(f"  → 이동: {url}")
    page.goto(url, wait_until=wait_until, timeout=timeout)


def action_click(page: Page, step: dict) -> None:
    selector = step["selector"]
    button = step.get("button", "left")
    double = step.get("double", False)
    timeout = step.get("timeout", 10000)
    print(f"  → 클릭: {selector}")
    locator = page.locator(selector).first
    locator.wait_for(state="visible", timeout=timeout)
    if double:
        locator.dbl_click(button=button)
    else:
        locator.click(button=button)


def action_type(page: Page, step: dict) -> None:
    selector = step["selector"]
    text = step["text"]
    clear = step.get("clear", False)
    delay = step.get("delay", 0)
    timeout = step.get("timeout", 10000)
    print(f"  → 타이핑 [{selector}]: {text!r}")
    locator = page.locator(selector).first
    locator.wait_for(state="visible", timeout=timeout)
    if clear:
        locator.fill("")
    locator.type(text, delay=delay)


def action_fill(page: Page, step: dict) -> None:
    """type 보다 빠름 — delay 없이 한 번에 채움"""
    selector = step["selector"]
    text = step["text"]
    timeout = step.get("timeout", 10000)
    print(f"  → 입력: [{selector}] = {text!r}")
    locator = page.locator(selector).first
    locator.wait_for(state="visible", timeout=timeout)
    locator.fill(text)


def action_press(page: Page, step: dict) -> None:
    selector = step.get("selector")
    key = step["key"]
    print(f"  → 키 입력: {key}")
    if selector:
        page.locator(selector).first.press(key)
    else:
        page.keyboard.press(key)


def action_wait(page: Page, step: dict) -> None:
    ms = step.get("ms", 0)
    selector = step.get("selector")
    state = step.get("state", "visible")
    timeout = step.get("timeout", 30000)
    if selector:
        print(f"  → 대기: {selector} ({state})")
        page.locator(selector).first.wait_for(state=state, timeout=timeout)
    else:
        print(f"  → 대기: {ms}ms")
        page.wait_for_timeout(ms)


def action_scroll(page: Page, step: dict) -> None:
    selector = step.get("selector")
    x = step.get("x", 0)
    y = step.get("y", 300)
    print(f"  → 스크롤: ({x}, {y})")
    if selector:
        page.locator(selector).first.scroll_into_view_if_needed()
    else:
        page.mouse.wheel(x, y)


def action_screenshot(page: Page, step: dict) -> None:
    path = step.get("path", f"screenshot_{int(time.time())}.png")
    full = step.get("full_page", False)
    print(f"  → 스크린샷: {path}")
    page.screenshot(path=path, full_page=full)


def action_select(page: Page, step: dict) -> None:
    selector = step["selector"]
    value = step.get("value")
    label = step.get("label")
    index = step.get("index")
    print(f"  → 선택: {selector}")
    locator = page.locator(selector).first
    if value is not None:
        locator.select_option(value=value)
    elif label is not None:
        locator.select_option(label=label)
    elif index is not None:
        locator.select_option(index=index)


def action_hover(page: Page, step: dict) -> None:
    selector = step["selector"]
    timeout = step.get("timeout", 10000)
    print(f"  → 호버: {selector}")
    page.locator(selector).first.hover()


def action_check(page: Page, step: dict) -> None:
    selector = step["selector"]
    checked = step.get("checked", True)
    print(f"  → 체크박스: {selector} = {checked}")
    locator = page.locator(selector).first
    if checked:
        locator.check()
    else:
        locator.uncheck()


def action_eval(page: Page, step: dict) -> None:
    script = step["script"]
    print(f"  → JS 실행: {script[:60]}{'...' if len(script) > 60 else ''}")
    page.evaluate(script)


def action_repeat(page: Page, step: dict) -> None:
    times = step.get("times", 1)
    steps = step.get("steps", [])
    print(f"  → 반복 {times}회")
    for i in range(times):
        print(f"    [반복 {i + 1}/{times}]")
        run_steps(page, steps)


HANDLERS = {
    "navigate": action_navigate,
    "click": action_click,
    "type": action_type,
    "fill": action_fill,
    "press": action_press,
    "wait": action_wait,
    "scroll": action_scroll,
    "screenshot": action_screenshot,
    "select": action_select,
    "hover": action_hover,
    "check": action_check,
    "eval": action_eval,
    "repeat": action_repeat,
}


# ── 실행 엔진 ─────────────────────────────────────────────────────────────────

def run_steps(page: Page, steps: list[dict]) -> None:
    for i, step in enumerate(steps):
        action = step.get("action", "").lower()
        label = step.get("label", "")
        desc = f"[{i + 1}] {action}" + (f" — {label}" if label else "")
        print(desc)

        handler = HANDLERS.get(action)
        if handler is None:
            print(f"  ⚠ 알 수 없는 액션: {action!r} — 건너뜀")
            continue

        try:
            handler(page, step)
        except Exception as e:
            on_error = step.get("on_error", "raise")
            print(f"  ✗ 오류: {e}")
            if on_error == "skip":
                continue
            elif on_error == "stop":
                print("  → 매크로 중단 (on_error=stop)")
                sys.exit(1)
            else:
                raise


def run_macro(config_path: str, headless: bool = False, slow_mo: int = 0,
              browser_type: str = "chromium") -> None:
    config_path = Path(config_path).resolve()
    with open(config_path, encoding="utf-8") as f:
        config = json.load(f)

    name = config.get("name", config_path.stem)
    steps = config.get("steps", [])
    settings = config.get("settings", {})

    # 설정 오버라이드 (CLI 인자 우선)
    headless = headless if headless else settings.get("headless", False)
    slow_mo = slow_mo if slow_mo else settings.get("slow_mo", 0)
    browser_type = browser_type or settings.get("browser", "chromium")
    viewport = settings.get("viewport", {"width": 1280, "height": 720})

    print(f"\n━━━ 매크로 시작: {name} ━━━")
    print(f"브라우저: {browser_type} | headless: {headless} | slow_mo: {slow_mo}ms")
    print(f"총 {len(steps)}개 스텝\n")

    with sync_playwright() as pw:
        browser_factory = getattr(pw, browser_type)
        browser: Browser = browser_factory.launch(
            headless=headless,
            slow_mo=slow_mo,
        )
        context: BrowserContext = browser.new_context(
            viewport=viewport,
            user_agent=settings.get("user_agent"),
            ignore_https_errors=settings.get("ignore_https_errors", True),
        )
        page: Page = context.new_page()

        try:
            run_steps(page, steps)
            print("\n✓ 매크로 완료")
        finally:
            context.close()
            browser.close()


# ── CLI ───────────────────────────────────────────────────────────────────────

def main() -> None:
    parser = argparse.ArgumentParser(
        description="JSON 설정 파일 기반 웹 클릭/타이핑 매크로 실행기",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="""
예시:
  python macro_runner.py examples/sample_macro.json
  python macro_runner.py examples/sample_macro.json --headless
  python macro_runner.py examples/login_macro.json --slow-mo 500 --browser firefox
        """,
    )
    parser.add_argument("config", help="매크로 JSON 설정 파일 경로")
    parser.add_argument("--headless", action="store_true", help="헤드리스 모드 (창 없이 실행)")
    parser.add_argument("--slow-mo", type=int, default=0, metavar="MS",
                        help="각 액션 사이 지연 시간 (ms)")
    parser.add_argument("--browser", choices=["chromium", "firefox", "webkit"],
                        default="chromium", help="브라우저 종류 (기본값: chromium)")
    args = parser.parse_args()

    run_macro(args.config, headless=args.headless,
              slow_mo=args.slow_mo, browser_type=args.browser)


if __name__ == "__main__":
    main()
