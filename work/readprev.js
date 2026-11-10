const fs=require("fs");
const j=JSON.parse(fs.readFileSync("work/_prev.json","utf8"));
const names=["Castle","Rampart","Tower","Inferno","Necropolis","Dungeon","Stronghold","Fortress","Conflux","Cove","Factory","Bulwark"];
for(const k of ["0","2","3","4","5","6","7","8","9","10","11"]){const a=j.town_buildings.specials[k]||[];console.log("PREV specials["+k+"] "+names[+k]+":",JSON.stringify(a));}