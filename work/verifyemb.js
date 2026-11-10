const fs=require("fs");
const j=JSON.parse(fs.readFileSync("work/_embedded.json","utf8"));
const names=["Castle","Rampart","Tower","Inferno","Necropolis","Dungeon","Stronghold","Fortress","Conflux","Cove","Factory","Bulwark"];
let bad=0;
for(const k of ["0","2","3","4","5","6","7","8"]){const v=j.town_buildings.specials[k][7];if(v){console.log("STILL_SET",names[+k],"[7]=",v);bad++;}}
for(const k of ["9","10","11"]){console.log("keep",names[+k],"[7]=",JSON.stringify(j.town_buildings.specials[k][7]));}
console.log("remaining_bad_standard="+bad);