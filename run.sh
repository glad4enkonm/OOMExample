#!/bin/bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
IMAGE="oom-example"

echo "================================"
echo "  Building Docker image..."
echo "================================"
docker build -t "$IMAGE" "$SCRIPT_DIR"

echo ""
echo "================================"
echo "  Running experiments"
echo "================================"

run_exp() {
    local exp=$1
    local desc=$2
    local mem=${3:-128m}
    echo ""
    echo "--- Experiment $exp: $desc ---"
    echo "    Memory limit: $mem"
    docker run --rm \
        -m "$mem" --memory-swap="$mem" \
        "$IMAGE" "$exp"
    local code=$?
    if [ $code -eq 137 ]; then
        echo "    >>> Process killed by OOM killer / SIGKILL (uncatchable)"
    elif [ $code -eq 139 ]; then
        echo "    >>> Process killed by SIGSEGV"
    elif [ $code -ne 0 ]; then
        echo "    >>> Exited with code $code"
    fi
}

run_exp 1 "Large value type (4KB), Unbounded" 128m
run_exp 2 "Large ref type (byte[4KB]), Unbounded" 128m
run_exp 3 "Small value type (int), Unbounded" 128m
run_exp 4 "Large value type (4KB), Bounded(16)" 128m

echo ""
echo "================================"
echo "  All experiments completed"
echo "================================"
