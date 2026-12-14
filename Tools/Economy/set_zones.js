// usage: node set_zones.js <trackId> <z1,z2,...>  -> rewrites that track's tier zones in econ_model.js
'use strict';
const fs = require('fs');
const path = require('path');
const file = path.join(__dirname, 'econ_model.js');
let s = fs.readFileSync(file, 'utf8');
const id = process.argv[2];
const zones = process.argv[3].split(',').map(Number);
const start = s.indexOf("track('" + id + "'");
if (start < 0) throw new Error('no track ' + id);
const z = s.indexOf('zones: [', start);
const end = s.indexOf(']', z);
s = s.slice(0, z) + 'zones: [' + zones.join(', ') + s.slice(end);
fs.writeFileSync(file, s);
console.log(id, zones.join(','));
