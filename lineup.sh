#!/bin/sh
# Testing aid: photographs every character, the old way and with the new 3D models, and puts the
# pictures side by side in screenshots/compare-*.png. Needs a Debug build and the montage helper
# (any image tool works; this one is a tiny raylib program).
cd "$(dirname "$0")"
EXE=OgreFalls/bin/Debug/net10.0/OgreFalls.exe
OUT=screenshots
MONTAGE="${MONTAGE:-montage}"
shot() { timeout 120 $EXE --lineup "$2" "F:/source/repos/OgreFalls/$OUT/$1.png" > /dev/null 2>&1; }
groups() {
  name=$1; shift; i=0; files=""
  for g in "$@"; do
    i=$((i+1))
    OGREFALLS_CLASSIC=1 shot "$name-$i-before" "$g"
    shot "$name-$i-after" "$g"
    files="$files $OUT/$name-$i-before.png $OUT/$name-$i-after.png"
  done
  "$MONTAGE" "$OUT/compare-$name.png" 2 0.5 $files
}
groups people \
  warrior,archer,cleric,mage,smith,priest,wizard,ferryman \
  villager,villager2,villager3,innkeeper,shopkeeper,witchdoctor,swamphag,lizardman \
  bandit,banditlord,goblin,hobgoblin,orc,zombie,mummy,skeleton
groups monsters \
  rat,wolf,slime,bat,boar,spider,crab,bear \
  direwolf,harpy,wraith,seaserpent,golem,troll,wyvern,ogre \
  shaman,brute,leech,boglurker,marshtroll,scorpion,sandviper,dunedrake \
  djinn,fireimp,salamander,hellhound,magmagolem,firewyrm,wasp,panther \
  python,ape,frostwolf,polarbear,yeti,frostwraith,frostgiant,spiderqueen \
  wraithlord,ogreking
