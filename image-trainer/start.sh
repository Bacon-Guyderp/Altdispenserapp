#!/usr/bin/env bash
# Installs everything into this folder on the first run, then starts the program.
set -euo pipefail
cd "$(dirname "$0")"
export UV_PYTHON_INSTALL_DIR="$PWD/.runtime/python"

if ! cmp -s requirements.txt .venv/installed.txt; then
    UV="$(command -v uv || echo "$PWD/.runtime/uv")"
    if [ ! -x "$UV" ]; then
        curl -LsSf https://astral.sh/uv/install.sh | env UV_UNMANAGED_INSTALL="$PWD/.runtime" sh
    fi
    echo "Setting up. This downloads a few GB and only happens once."
    [ -x .venv/bin/python ] || "$UV" venv --python 3.13 .venv
    "$UV" pip install --python .venv --torch-backend=auto "torch>=2.6,<3" torchvision
    "$UV" pip install --python .venv -r requirements.txt
    cp requirements.txt .venv/installed.txt
fi
exec .venv/bin/python app.py "$@"
