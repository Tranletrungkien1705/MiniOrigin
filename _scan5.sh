#!/bin/bash
cd D:/idocNet/2017.A.iNOS.InBrand/Dev/.svn/pristine
echo "=== FarmManager ==="
f=$(grep -rl "class MstFarmManager" . 2>/dev/null | head -1); echo "FILE=$f"; cat "$f"
echo "=== AreaMarketProvider ==="
f=$(grep -rl "class MstAreaMarketProvider" . 2>/dev/null | head -1); echo "FILE=$f"; cat "$f"
