// Renders an SVG or HTML storyboard to PNG with headless Edge: no window, its own throwaway profile under %TEMP%
// (the user's browser profile is never used). Usage: node render.js <in.svg|in.html> <out.png> [width height]
'use strict';
const path = require('path');
const fs = require('fs');
const { execFileSync } = require('child_process');
const [input, output, w = '1920', h = '1080'] = process.argv.slice(2);
if (!input || !output) {
    console.error('usage: node render.js <in.svg|in.html> <out.png> [width height]');
    process.exit(2);
}
const edge = 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
const profile = path.join(process.env.TEMP, 'dm_ov5', 'edge_profile');
fs.mkdirSync(profile, { recursive: true });
const url = 'file:///' + path.resolve(input).replace(/\\/g, '/');
execFileSync(edge, [
    '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run', '--no-default-browser-check',
    '--disable-extensions', '--user-data-dir=' + profile, '--screenshot=' + path.resolve(output),
    '--window-size=' + w + ',' + h, '--force-device-scale-factor=1', url
], { stdio: 'pipe', timeout: 60000 });
console.log('rendered ' + output);
