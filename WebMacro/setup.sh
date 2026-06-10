#!/bin/bash
# 의존성 설치 및 브라우저 다운로드
set -e

echo "=== WebMacro 설치 ==="
pip3 install -r requirements.txt
python3 -m playwright install chromium
echo "=== 설치 완료 ==="
