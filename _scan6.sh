#!/bin/bash
cd D:/idocNet/2017.A.iNOS.InBrand/Dev/.svn/pristine
echo "=== FarmProvider ==="
f=$(grep -rl "class MstFarmProvider" . 2>/dev/null | head -1); echo "FILE=$f"; cat "$f"
echo "=== FarmType entity ==="
grep -rl "class MstFarmType\b" . 2>/dev/null | head -1
echo "=== FarmLevelType entity ==="
grep -rl "class MstFarmLevelType\b" . 2>/dev/null | head -1
echo "=== FarmTypeManager ==="
grep -rl "class MstFarmTypeManager" . 2>/dev/null | head -1
echo "=== FarmLevelTypeManager ==="
grep -rl "class MstFarmLevelTypeManager" . 2>/dev/null | head -1
