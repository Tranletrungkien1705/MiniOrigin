#!/bin/bash
cd D:/idocNet/2017.A.iNOS.InBrand/Dev/.svn/pristine
grep -rho 'class Mst[A-Za-z]*Manager' . 2>/dev/null | sort -u
echo "=== PROVIDERS ==="
grep -rho 'class Mst[A-Za-z]*Provider' . 2>/dev/null | sort -u
