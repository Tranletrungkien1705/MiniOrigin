#!/bin/bash
cd D:/idocNet/2017.A.iNOS.InBrand/Dev/.svn/pristine
echo "=== FarmManager file ==="
grep -rl "class MstFarmManager" . 2>/dev/null
echo "=== MstFarm entity ==="
grep -rl "class MstFarm\b" . 2>/dev/null
echo "=== MstAreaMarket entity ==="
grep -rl "class MstAreaMarket\b" . 2>/dev/null
echo "=== MstInventoryBlock entity ==="
grep -rl "class MstInventoryBlock\b" . 2>/dev/null
