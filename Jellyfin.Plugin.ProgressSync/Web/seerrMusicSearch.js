const SECTION_ID = 'progressSyncSeerrMusicResults';
const STYLE_ID = 'progressSyncSeerrMusicStyles';
const SEARCH_DELAY_MS = 350;

let searchPageObserver;
let searchInput;
let searchSection;
let searchTimer;
let searchSequence = 0;
let configuredUserId;
let configuredState;

export default function initializeSeerrMusicSearch() {
    if (window.__progressSyncSeerrMusicSearch) {
        return;
    }
    window.__progressSyncSeerrMusicSearch = true;

    addStyles();
    document.addEventListener('viewshow', onViewShow);
    searchPageObserver = new MutationObserver(ensureSearchPage);
    searchPageObserver.observe(document.documentElement, { childList: true, subtree: true });
    ensureSearchPage();
}

function addStyles() {
    if (document.getElementById(STYLE_ID)) {
        return;
    }

    const style = document.createElement('style');
    style.id = STYLE_ID;
    style.textContent = ''
        + '.psSeerrMusicSection{margin:1.5em 0;padding:1em;border:1px solid rgba(255,255,255,.12);border-radius:8px;background:rgba(255,255,255,.035)}'
        + '.psSeerrMusicSection[hidden]{display:none!important}'
        + '.psSeerrMusicTitle{margin:0 0 .75em;font-size:1.35em}'
        + '.psSeerrMusicStatus{min-height:1.5em;margin:.4em 0 1em;color:var(--secondary-text-color,#aaa)}'
        + '.psSeerrMusicGroup{margin:1em 0}'
        + '.psSeerrMusicGroupTitle{margin:.5em 0;font-size:1.05em}'
        + '.psSeerrMusicResult{display:flex;align-items:center;justify-content:space-between;gap:1em;padding:.7em 0;border-top:1px solid rgba(255,255,255,.08)}'
        + '.psSeerrMusicText{min-width:0}'
        + '.psSeerrMusicName{font-weight:600;overflow-wrap:anywhere}'
        + '.psSeerrMusicDescription{margin-top:.2em;color:var(--secondary-text-color,#aaa);font-size:.9em}'
        + '.psSeerrMusicArtistAlbums{padding-left:1em}'
        + '.psSeerrMusicButton{flex:0 0 auto}'
        + '@media(max-width:600px){.psSeerrMusicResult{align-items:flex-start;flex-direction:column}}';
    document.head.appendChild(style);
}

function onViewShow(event) {
    ensureSearchPage();
    if (event.target && event.target.id === 'searchPage') {
        runSearch();
    }
}

function ensureSearchPage() {
    const page = document.querySelector('#searchPage');
    const input = page && page.querySelector('#searchTextInput');
    if (!page || !input) {
        return;
    }

    if (input !== searchInput) {
        searchInput = input;
        searchInput.addEventListener('input', queueSearch);
        searchInput.addEventListener('change', queueSearch);
    }

    const container = page.querySelector('.searchResults, [class*="searchResults"], .padded-top.padded-bottom-page') || page;
    if (!searchSection) {
        searchSection = document.createElement('section');
        searchSection.id = SECTION_ID;
        searchSection.className = 'psSeerrMusicSection';
        searchSection.hidden = true;

        const title = document.createElement('h2');
        title.className = 'psSeerrMusicTitle';
        title.textContent = 'SeerrNG Music';
        searchSection.appendChild(title);

        const status = document.createElement('div');
        status.className = 'psSeerrMusicStatus';
        status.setAttribute('role', 'status');
        status.setAttribute('aria-live', 'polite');
        searchSection.appendChild(status);

        const results = document.createElement('div');
        results.className = 'psSeerrMusicResults';
        searchSection.appendChild(results);
    }

    if (searchSection.parentElement !== container) {
        container.appendChild(searchSection);
    }
}

function queueSearch() {
    clearTimeout(searchTimer);
    const query = searchInput ? searchInput.value.trim() : '';
    if (query.length < 2) {
        searchSequence++;
        if (searchSection) {
            searchSection.hidden = true;
            setStatus('');
            clearResults();
        }
        return;
    }

    searchTimer = setTimeout(runSearch, SEARCH_DELAY_MS);
}

async function runSearch() {
    const apiClient = window.ApiClient;
    const userId = apiClient && typeof apiClient.getCurrentUserId === 'function'
        ? apiClient.getCurrentUserId()
        : null;
    const query = searchInput ? searchInput.value.trim() : '';
    if (!searchSection || !apiClient || !userId || query.length < 2) {
        return;
    }

    const sequence = ++searchSequence;
    searchSection.hidden = false;
    clearResults();
    setStatus('Searching music…');

    try {
        const enabled = await isConfigured(apiClient, userId);
        if (!isCurrentSearch(apiClient, userId, sequence, query)) {
            return;
        }
        if (!enabled) {
            searchSection.hidden = true;
            return;
        }

        const result = await apiClient.getJSON(apiClient.getUrl(
            'ProgressSync/SeerrMusic/Search?query=' + encodeURIComponent(query)
        ));
        if (!isCurrentSearch(apiClient, userId, sequence, query)) {
            return;
        }
        renderResults(result);
    } catch (error) {
        if (isCurrentSearch(apiClient, userId, sequence)) {
            setStatus('Could not search SeerrNG music (' + errorText(error) + ').');
            console.warn('[ProgressSync]', 'SeerrNG music search failed', error);
        }
    }
}

async function isConfigured(apiClient, userId) {
    if (configuredUserId === userId && configuredState !== undefined) {
        return configuredState;
    }

    const status = await apiClient.getJSON(apiClient.getUrl('ProgressSync/SeerrMusic/Status'));
    configuredUserId = userId;
    configuredState = status.IsConfigured === true;
    return configuredState;
}

function isCurrentSearch(apiClient, userId, sequence, query) {
    return sequence === searchSequence
        && window.ApiClient === apiClient
        && apiClient.getCurrentUserId() === userId
        && searchInput
        && searchInput.value.trim() === query;
}

function renderResults(data) {
    clearResults();
    const groups = [
        ['Artists', Array.isArray(data.artists) ? data.artists : []],
        ['Albums', Array.isArray(data.albums) ? data.albums : []],
        ['Tracks', Array.isArray(data.tracks) ? data.tracks : []]
    ];
    let total = 0;

    for (const [label, items] of groups) {
        if (!items.length) {
            continue;
        }

        const group = document.createElement('div');
        group.className = 'psSeerrMusicGroup';
        const heading = document.createElement('h3');
        heading.className = 'psSeerrMusicGroupTitle';
        heading.textContent = label;
        group.appendChild(heading);

        for (const item of items.slice(0, 8)) {
            if (label === 'Artists') {
                renderArtist(group, item);
            } else if (label === 'Albums') {
                renderAlbum(group, item);
            } else {
                renderTrack(group, item);
            }
            total++;
        }
        searchSection.querySelector('.psSeerrMusicResults').appendChild(group);
    }

    setStatus(total ? 'Found ' + total + ' music results.' : 'No artists, albums, or tracks found.');
}

function renderArtist(container, artist) {
    const row = makeResultRow(
        artist.name || artist.title || 'Unknown artist',
        artist.area || artist.disambiguation || 'Artist'
    );
    const details = document.createElement('div');
    details.className = 'psSeerrMusicArtistAlbums';
    details.hidden = true;
    const button = makeButton('Show albums', 'Browse albums for this artist');
    let loaded = false;
    let loading = false;
    const artistId = getString(artist, ['mbid', 'id']);

    button.addEventListener('click', async function () {
        if (loading) {
            return;
        }
        if (loaded) {
            details.hidden = !details.hidden;
            return;
        }
        if (!artistId) {
            details.textContent = 'SeerrNG did not provide an artist ID.';
            details.hidden = false;
            return;
        }

        loading = true;
        button.disabled = true;
        button.textContent = 'Loading albums…';
        try {
            const apiClient = window.ApiClient;
            const url = apiClient.getUrl('ProgressSync/SeerrMusic/Artist/' + encodeURIComponent(artistId));
            const response = await apiClient.getJSON(url);
            const releases = Array.isArray(response.releaseGroups) ? response.releaseGroups : [];
            details.replaceChildren();
            if (!releases.length) {
                details.textContent = 'No albums found for this artist.';
            } else {
                for (const release of releases.slice(0, 30)) {
                    renderAlbum(details, {
                        ...release,
                        artistName: artist.name || artist.title || ''
                    });
                }
            }
            loaded = true;
            details.hidden = false;
            button.textContent = 'Hide albums';
        } catch (error) {
            details.textContent = 'Could not load artist albums (' + errorText(error) + ').';
            details.hidden = false;
            console.warn('[ProgressSync]', 'SeerrNG artist lookup failed', error);
        } finally {
            loading = false;
            button.disabled = false;
        }
    });

    row.appendChild(button);
    container.appendChild(row);
    container.appendChild(details);
}

function renderAlbum(container, album) {
    const title = album.title || album.name || 'Unknown album';
    const artist = album.artistName || artistCredit(album) || '';
    const row = makeResultRow(title, artist);
    const albumId = getString(album, ['mbid', 'id']);
    if (albumId) {
        row.appendChild(makeRequestButton(albumId, title));
    }
    container.appendChild(row);
}

function renderTrack(container, track) {
    const title = track.title || track.name || 'Unknown track';
    const albumTitle = track.albumName || track.albumTitle || 'its album';
    const details = [track.artistName || artistCredit(track), albumTitle].filter(Boolean).join(' · ');
    const row = makeResultRow(title, details);
    const albumId = getString(track, ['albumMbid', 'albumId']);
    if (albumId) {
        row.appendChild(makeRequestButton(albumId, albumTitle, 'Request album'));
    } else {
        row.appendChild(makeButton('Album unavailable', 'No album ID was returned for this track', true));
    }
    container.appendChild(row);
}

function makeResultRow(title, description) {
    const row = document.createElement('div');
    row.className = 'psSeerrMusicResult';
    const text = document.createElement('div');
    text.className = 'psSeerrMusicText';
    const name = document.createElement('div');
    name.className = 'psSeerrMusicName';
    name.textContent = title;
    text.appendChild(name);
    if (description) {
        const detail = document.createElement('div');
        detail.className = 'psSeerrMusicDescription';
        detail.textContent = description;
        text.appendChild(detail);
    }
    row.appendChild(text);
    return row;
}

function makeRequestButton(albumId, albumName, label = 'Request album') {
    const button = makeButton(label, label);
    button.addEventListener('click', async function () {
        const apiClient = window.ApiClient;
        const userId = apiClient && apiClient.getCurrentUserId();
        if (!apiClient || !userId || button.disabled) {
            return;
        }

        button.disabled = true;
        button.textContent = 'Requesting…';
        try {
            await apiClient.ajax({
                type: 'POST',
                url: apiClient.getUrl('ProgressSync/SeerrMusic/Request'),
                data: JSON.stringify({ MusicBrainzId: albumId }),
                contentType: 'application/json'
            });
            if (window.ApiClient === apiClient && apiClient.getCurrentUserId() === userId) {
                button.textContent = 'Requested';
                setStatus('Requested ' + albumName + '. SeerrNG will handle approval and Lidarr delivery.');
            }
        } catch (error) {
            if (window.ApiClient === apiClient && apiClient.getCurrentUserId() === userId) {
                button.disabled = false;
                button.textContent = label;
                setStatus('Could not request ' + albumName + ' (' + errorText(error) + ').');
                console.warn('[ProgressSync]', 'SeerrNG music request failed', error);
            }
        }
    });
    return button;
}

function makeButton(label, title, disabled = false) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'emby-button raised psSeerrMusicButton';
    button.textContent = label;
    button.title = title;
    button.disabled = disabled;
    return button;
}

function artistCredit(item) {
    const credit = item['artist-credit'] || item.artistCredit;
    if (Array.isArray(credit)) {
        return credit.map(part => typeof part === 'string' ? part : part.name || part.artist?.name || '')
            .filter(Boolean)
            .join('');
    }
    return '';
}

function getString(item, names) {
    for (const name of names) {
        if (typeof item[name] === 'string' && item[name].length > 0) {
            return item[name];
        }
    }
    return '';
}

function clearResults() {
    const results = searchSection && searchSection.querySelector('.psSeerrMusicResults');
    if (results) {
        results.replaceChildren();
    }
}

function setStatus(message) {
    const status = searchSection && searchSection.querySelector('.psSeerrMusicStatus');
    if (status) {
        status.textContent = message;
    }
}

function errorText(error) {
    return error && typeof error.status === 'number' ? 'HTTP ' + error.status : 'network error';
}
