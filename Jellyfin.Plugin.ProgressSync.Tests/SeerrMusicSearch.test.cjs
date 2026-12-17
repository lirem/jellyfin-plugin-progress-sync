const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../Jellyfin.Plugin.ProgressSync/Web/seerrMusicSearch.js'), 'utf8');

test('SeerrNG search adds a separate music section without claiming Jellyfin Enhanced Seerr sections', () => {
    assert.match(source, /psSeerrMusicSection/);
    assert.doesNotMatch(source, /verticalSection|jellyseerr-section|jellyseerrSection/i);
    assert.match(source, /ProgressSync\/SeerrMusic\/Search/);
    assert.match(source, /ProgressSync\/SeerrMusic\/Request/);
    assert.match(source, /ProgressSync\/SeerrMusic\/Artist/);
});
