#!/bin/bash
cd D:/idocNet/2017.A.iNOS.InBrand/Dev/.svn/pristine
for name in MstAreaMarket MstFarm MstInventoryBlock MstInventoryOutType MstInvInType MstInventoryInDryType; do
  echo "########## $name ##########"
  grep -rl "class ${name}Manager" . 2>/dev/null | head -1
done
