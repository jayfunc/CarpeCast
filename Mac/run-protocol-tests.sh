#!/bin/bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/Mac/build"
VECTORS="$ROOT/shared/protocol/vectors"

mkdir -p "$OUT"
swiftc -O -swift-version 5 \
    "$ROOT/Mac/CarpeCast-Swift/Protocol.swift" \
    "$ROOT/Mac/ProtocolTests/main.swift" \
    -o "$OUT/protocol-tests"

"$OUT/protocol-tests" "$VECTORS"
