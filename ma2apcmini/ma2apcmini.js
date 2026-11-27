//ma2apcmini v 1.4.0 by ArtGateOne
var easymidi = require('easymidi');
var W3CWebSocket = require('websocket')
    .w3cwebsocket;
var MA2_URL = 'ws://127.0.0.1:80/?ma=1'; //U can change localhost(127.0.0.1) to Your console IP address. The ?ma=1 query is what the official web remote uses.
var client = null;
var VERSION = (function () {
    try { return require("./package.json").version; } catch (e) { return "?"; }
})();


// reconnect/shutdown state
var intervalHandle = null;
var heartbeatHandle = null;
var reconnectTimer = null;
var connectTimer = null;
var lastMessageAt = 0;
var lastPlaybacksAt = 0;
var openedAt = 0;
var loggedIn = false;
var shuttingDown = false;
var reconnectAttempts = 0;
var nextReconnectMinMs = 0;
var RECONNECT_BASE_MS = 2000;
var RECONNECT_MAX_MS = 30000;
var RECONNECT_SLOW_MS = 15000; // after "limit reached", remote login off, login refused
var HEARTBEAT_INTERVAL_MS = 1250;
var WATCHDOG_TIMEOUT_MS = 5000; // no message at all from the desk
var CONNECT_TIMEOUT_MS = 8000; // TCP/WebSocket handshake
var LOGIN_TIMEOUT_MS = 10000; // socket open but login never completed
var PLAYBACKS_TIMEOUT_MS = 10000; // logged in, but no executor data (stale session)

// APC mini (MIDI) supervision
var MIDI_POLL_MS = 2000; // check port list + send identity probe
var MIDI_PROBE_TIMEOUT_MS = 10000; // device answered probes before, now silent -> reopen
var LED_REFRESH_MS = 30000; // forget LED cache so a power-cycled pad gets repainted
var STATUS_INTERVAL_MS = 300000; // periodic status line


//config
var wing = 1;   //set wing 1, 2 or 3
var pageselect = 2;   //set page select mode - 0-off, 1-only exec buttons(5), 2-exec buttons and faders together(5)
var midi_in = 'APC MINI';     //set correct midi in device name
var midi_out = 'APC MINI';    //set correct midi out device name


//global variables
var blackout = 0;
var pageIndex = 0;  //button page
var pageIndex2 = 0; //fader page
var request = 0;
var interval_on = 0;
var session = 0;
var ledmatrix = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 5, 5, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 5, 0, 5, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
var faderValue = [0, 0, 0, 0, 0.002, 0.006, 0.01, 0.014, 0.018, 0.022, 0.026, 0.03, 0.034, 0.038, 0.042, 0.046, 0.05, 0.053, 0.057, 0.061, 0.065, 0.069, 0.073, 0.077, 0.081, 0.085, 0.089, 0.093, 0.097, 0.1, 0.104, 0.108, 0.112, 0.116, 0.12, 0.124, 0.128, 0.132, 0.136, 0.14, 0.15, 0.16, 0.17, 0.18, 0.19, 0.2, 0.21, 0.22, 0.23, 0.24, 0.25, 0.26, 0.27, 0.28, 0.29, 0.3, 0.31, 0.32, 0.33, 0.34, 0.35, 0.36, 0.37, 0.38, 0.39, 0.4, 0.41, 0.42, 0.43, 0.44, 0.45, 0.46, 0.47, 0.48, 0.49, 0.5, 0.51, 0.52, 0.53, 0.54, 0.55, 0.56, 0.57, 0.58, 0.59, 0.6, 0.61, 0.62, 0.63, 0.64, 0.65, 0.66, 0.67, 0.68, 0.69, 0.7, 0.71, 0.72, 0.73, 0.74, 0.75, 0.76, 0.77, 0.78, 0.79, 0.8, 0.81, 0.82, 0.83, 0.84, 0.85, 0.86, 0.87, 0.88, 0.89, 0.9, 0.91, 0.92, 0.93, 0.94, 0.95, 0.96, 0.97, 0.98, 0.99, 1, 1, 1];
var faderValueMem = [0, 0, 0];
var faderTime = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
const NS_PER_SEC = 1e9;


if (wing == 1) {
    faderValueMem[56] = 1;
    var buttons = [0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7, 175, 176, 177, 178, 179, 180, 181, 182, 160, 161, 162, 163, 164, 165, 166, 167, 145, 146, 147, 148, 149, 150, 151, 152, 130, 131, 132, 133, 134, 135, 136, 137, 115, 116, 117, 118, 119, 120, 121, 122, 100, 101, 102, 103, 104, 105, 106, 107];
} else if (wing == 2) {
    var buttons = [7, 8, 9, 10, 11, 12, 13, 14, 7, 8, 9, 10, 11, 12, 13, 14, 182, 183, 184, 185, 186, 187, 188, 189, 167, 168, 169, 170, 171, 172, 173, 174, 152, 153, 154, 155, 156, 157, 158, 159, 137, 138, 139, 140, 141, 142, 143, 144, 122, 123, 124, 125, 126, 127, 128, 129, 107, 108, 109, 110, 111, 112, 113, 114];
} else if (wing == 3) {
    faderValueMem[56] = 1;
    var buttons = [15, 16, 17, 18, 19, 20, 21, 22, 15, 16, 17, 18, 19, 20, 21, 22, 180, 181, 182, 183, 184, 185, 186, 187, 170, 171, 172, 173, 174, 175, 176, 177, 160, 161, 162, 163, 164, 165, 166, 167, 150, 151, 152, 153, 154, 155, 156, 157, 140, 141, 142, 143, 144, 145, 146, 147, 130, 131, 132, 133, 134, 135, 136, 137];
}



for (var i = 48; i <= 56; i++) { //fader time set
    faderTime[i] = process.hrtime();
}

//sleep function
function sleep(time, callback) {
    var stop = new Date()
        .getTime();
    while (new Date()
        .getTime() < stop + time) {
        ;
    }
    callback();
}


//interval send data to server function
function interval() {
    if (!client || client.readyState !== client.OPEN) return;
    if (session > 0) {
        if (wing == 1) {
            client.send('{"requestType":"playbacks","startIndex":[100],"itemsCount":[90],"pageIndex":' + pageIndex + ',"itemsType":[3],"view":3,"execButtonViewMode":2,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}')
            client.send('{"requestType":"playbacks","startIndex":[0],"itemsCount":[10],"pageIndex":' + pageIndex2 + ',"itemsType":[2],"view":2,"execButtonViewMode":1,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}');
        }
        else if (wing == 2) {
            client.send('{"requestType":"playbacks","startIndex":[100],"itemsCount":[90],"pageIndex":' + pageIndex + ',"itemsType":[3],"view":3,"execButtonViewMode":2,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}')
            client.send('{"requestType":"playbacks","startIndex":[0],"itemsCount":[15],"pageIndex":' + pageIndex2 + ',"itemsType":[2],"view":2,"execButtonViewMode":1,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}');
        }
        else if (wing == 3) {
            client.send('{"requestType":"playbacks","startIndex":[130],"itemsCount":[60],"pageIndex":' + pageIndex + ',"itemsType":[3],"view":3,"execButtonViewMode":2,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}')
            client.send('{"requestType":"playbacks","startIndex":[15],"itemsCount":[10],"pageIndex":' + pageIndex2 + ',"itemsType":[2],"view":2,"execButtonViewMode":1,"buttonsViewMode":0,"session":' + session + ',"maxRequests":1}');

        }
    }
}


//midi clear function
function midiclear() {
    for (var i = 0; i < 90; i++) {
        ledmatrix[i] = 0;
        output.send('noteon', { note: i, velocity: 0, channel: 0 });
        sleep(10, function () {});
    }
    return;
}

function log(msg) {
    console.log(new Date().toLocaleTimeString() + ' ' + msg);
}

//clear terminal
//console.log('\033[2J');

//display info
console.log('ma2apcmini v' + VERSION);
console.log('Akai APC mini MA2 WING ' + wing);
console.log(' ');

//display all midi devices
try {
    console.log('Midi IN');
    console.log(easymidi.getInputs());
    console.log('Midi OUT');
    console.log(easymidi.getOutputs());
} catch (e) {
    console.log('Cannot list MIDI devices: ' + (e && e.message));
}

console.log(' ');

//MIDI DEVICE-----------------
// The APC mini can vanish at any time (USB unplugged, hub/USB power saving,
// driver hiccup). easymidi/RtMidi does not tell us when that happens - the
// input just goes silent. So we supervise it: poll the port list, probe the
// device with a MIDI identity request, and reopen + repaint when needed.
var input = null;
var midiOut = null;
var midiReady = false;
var midiOpenedOnce = false;
var midiProbeSupported = false; // set once the device answered an identity request
var lastProbeReplyAt = 0;
var lastMidiInAt = 0;
var lastLedRefreshAt = 0;
var midiSendCount = 0;

// output.send() is used all over this file. This wrapper keeps those calls
// harmless while the APC is gone and notices when the port dies under us.
var output = {
    send: function (type, msg) {
        if (!midiReady || !midiOut) return;
        try {
            midiOut.send(type, msg);
            midiSendCount++;
        } catch (e) {
            midiLost('MIDI send failed (' + (e && e.message) + ')');
        }
    },
    close: function () {},
};

function midiPortsPresent() {
    try {
        return (
            easymidi.getInputs().includes(midi_in) &&
            easymidi.getOutputs().includes(midi_out)
        );
    } catch (e) {
        return false;
    }
}

function openMidi() {
    if (!midiPortsPresent()) return false;
    try {
        input = new easymidi.Input(midi_in);
        midiOut = new easymidi.Output(midi_out);
    } catch (e) {
        log('Opening APC mini failed: ' + (e && e.message));
        closeMidi();
        return false;
    }
    input.on('noteon', onNoteOn);
    input.on('noteoff', onNoteOff);
    input.on('cc', onCc);
    input.on('sysex', onSysex);
    midiReady = true;
    lastProbeReplyAt = Date.now();
    return true;
}

function closeMidi() {
    midiReady = false;
    if (input) {
        try { input.removeAllListeners(); } catch (e) {}
        try { input.close(); } catch (e) {}
    }
    if (midiOut) {
        try { midiOut.close(); } catch (e) {}
    }
    input = null;
    midiOut = null;
}

function midiLost(reason) {
    if (!midiReady) return;
    log(reason + ' -> waiting for APC mini to come back ...');
    closeMidi();
}

function onSysex(msg) {
    var b = msg && msg.bytes;
    // universal identity reply: F0 7E <dev> 06 02 ...
    if (b && b[1] === 0x7e && b[3] === 0x06 && b[4] === 0x02) {
        midiProbeSupported = true;
        lastProbeReplyAt = Date.now();
    }
}

function midiWatch() {
    if (shuttingDown) return;
    if (!midiReady) {
        if (openMidi()) {
            log('APC mini "' + midi_in + '" connected');
            initPads(!midiOpenedOnce);
            midiOpenedOnce = true;
        }
        return;
    }
    if (!midiPortsPresent()) {
        midiLost('APC mini disconnected');
        return;
    }
    if (
        midiProbeSupported &&
        Date.now() - lastProbeReplyAt > MIDI_PROBE_TIMEOUT_MS
    ) {
        // must answer again after the reopen before this check is re-armed,
        // so a device that simply stops answering probes is reopened only once
        midiProbeSupported = false;
        midiLost('APC mini stopped answering');
        return;
    }
    if (Date.now() - lastLedRefreshAt > LED_REFRESH_MS) {
        resetLedCache();
    }
    output.send('sysex', [0xf0, 0x7e, 0x7f, 0x06, 0x01, 0xf7]); // identity request
}

// forget what we think the pads show, so the next update repaints everything
function resetLedCache() {
    lastLedRefreshAt = Date.now();
    ledmatrix.fill(-1);
}

function showPageSelect() {
    if (pageselect > 0) {
        for (var n = 82; n <= 86; n++) {
            output.send('noteon', {
                note: n,
                velocity: n === pageIndex + 82 ? 1 : 0,
                channel: 0,
            });
        }
    }
}

function initPads(first) {
    if (first) {
        //sleep 1000
        sleep(1000, function () {
            // executes after one second, and blocks the thread
        });

        //clear led matrix and led status - display .2
        for (var i = 0; i < 90; i++) {
            output.send('noteon', { note: i, velocity: ledmatrix[i], channel: 0 });
            sleep(10, function () {});
        }
    } else {
        clearLeds();
        resetLedCache();
    }

    //turn on page select buttons
    showPageSelect();
}
//input.on('noteon', msg => console.log('noteon', msg.note, msg.velocity, msg.channel));
function onNoteOn(msg) {
    lastMidiInAt = Date.now();
    if (!client || client.readyState !== client.OPEN) return;

    if (msg.note >= 0 && msg.note <= 15) {

        if (msg.note < 8) {
            client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex2 + ',"buttonId":1,"pressed":true,"released":false,"type":0,"session":' + session + ',"maxRequests":0}');
        } else {
            client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex2 + ',"buttonId":2,"pressed":true,"released":false,"type":0,"session":' + session + ',"maxRequests":0}');

        }
    }

    if (msg.note >= 16 && msg.note <= 63) {
        client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex + ',"buttonId":0,"pressed":true,"released":false,"type":0,"session":' + session + ',"maxRequests":0}');
    }

    if (msg.note >= 64 && msg.note <= 71) {
        client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note - 64] + ',"pageIndex":' + pageIndex2 + ',"buttonId":0,"pressed":true,"released":false,"type":0,"session":' + session + ',"maxRequests":0}');
    }

    if (msg.note >= 82 && msg.note <= 86) {
        if (pageselect == 1) {
            output.send('noteon', { note: (pageIndex + 82), velocity: 0, channel: 0 });
            pageIndex = msg.note - 82;
            output.send('noteon', { note: (msg.note), velocity: 1, channel: 0 });
        }
        if (pageselect == 2) {
            output.send('noteon', { note: (pageIndex + 82), velocity: 0, channel: 0 });
            pageIndex = msg.note - 82;
            pageIndex2 = msg.note - 82;
            output.send('noteon', { note: (msg.note), velocity: 1, channel: 0 });
        }

    }



    if (msg.note == 98) {//Shift Button
        if (wing == 1 || wing == 3) {
                client.send('{"command":"SpecialMaster 2.1 At 0","session":' + session + ',"requestType":"command","maxRequests":0}');
                blackout = 1;
        } else if (wing == 2) {
            client.send('{"command":"Learn SpecialMaster 3.1","session":' + session + ',"requestType":"command","maxRequests":0}');
        }
    }


}


function onNoteOff(msg) {
    lastMidiInAt = Date.now();
    if (!client || client.readyState !== client.OPEN) return;

    if (msg.note >= 0 && msg.note <= 15) {

        if (msg.note < 8) {
            client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex2 + ',"buttonId":1,"pressed":false,"released":true,"type":0,"session":' + session + ',"maxRequests":0}');
        } else {
            client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex2 + ',"buttonId":2,"pressed":false,"released":true,"type":0,"session":' + session + ',"maxRequests":0}');

        }
    }

    if (msg.note >= 16 && msg.note <= 63) {
        client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note] + ',"pageIndex":' + pageIndex + ',"buttonId":0,"pressed":false,"released":true,"type":0,"session":' + session + ',"maxRequests":0}');
    }

    if (msg.note >= 64 && msg.note <= 71) {
        client.send('{"requestType":"playbacks_userInput","cmdline":"","execIndex":' + buttons[msg.note - 64] + ',"pageIndex":' + pageIndex2 + ',"buttonId":0,"pressed":false,"released":true,"type":0,"session":' + session + ',"maxRequests":0}');
    }

    if (msg.note == 98) {//Shift Button
        if (wing == 1 || wing == 3) {
            client.send('{"command":"SpecialMaster 2.1 At ' + faderValueMem[56] * 100 + '","session":' + session + ',"requestType":"command","maxRequests":0}');
            blackout = 0;
        }
    }

}

function onCc(msg) {
    lastMidiInAt = Date.now();
    if (!client || client.readyState !== client.OPEN) return;
    var diff = process.hrtime(faderTime[msg.controller]);
    if ((diff[0] * NS_PER_SEC + diff[1]) >= 50000000 || msg.value == 0 || msg.value == 127) {

        faderTime[msg.controller] = process.hrtime();

        faderValueMem[msg.controller] = faderValue[msg.value];

        if (msg.controller == 56) {
            if (wing == 1 || wing == 3) {
                if (blackout == 0) { client.send('{"command":"SpecialMaster 2.1 At ' + (faderValue[msg.value] * 100) + '","session":' + session + ',"requestType":"command","maxRequests":0}'); }
            }
            else if (wing == 2) { client.send('{"command":"SpecialMaster 3.1 At ' + (faderValue[msg.value] * 225) + '","session":' + session + ',"requestType":"command","maxRequests":0}'); }
        } else {
            client.send('{"requestType":"playbacks_userInput","execIndex":' + buttons[msg.controller - 48] + ',"pageIndex":' + pageIndex2 + ',"faderValue":' + faderValue[msg.value] + ',"type":1,"session":' + session + ',"maxRequests":0}');
        }
    }
}




//WEBSOCKET-------------------
// Everything below keeps retrying forever: grandMA2 may be closed, restarting,
// the network may drop, or the desk may silently drop our session. None of
// that should end the program - the pads just go dark until we are back.

function scheduleReconnect() {
    if (shuttingDown) return;
    if (reconnectTimer) clearTimeout(reconnectTimer);
    var delay = Math.min(
        RECONNECT_MAX_MS,
        RECONNECT_BASE_MS * Math.pow(2, reconnectAttempts)
    );
    if (delay < nextReconnectMinMs) delay = nextReconnectMinMs;
    nextReconnectMinMs = 0;
    reconnectAttempts++;
    log(
        "Reconnecting to grandMA2 in " +
            Math.round(delay / 1000) +
            "s (attempt " +
            reconnectAttempts +
            ")..."
    );
    reconnectTimer = setTimeout(function () {
        reconnectTimer = null;
        connect();
    }, delay);
}

function clearLeds() {
    for (var n = 0; n < 90; n++) {
        output.send("noteon", { note: n, velocity: 0, channel: 0 });
    }
}

function startHeartbeat() {
    stopHeartbeat();
    lastMessageAt = Date.now();
    heartbeatHandle = setInterval(heartbeatTick, HEARTBEAT_INTERVAL_MS);
}

function heartbeatTick() {
    var ws = client;
    if (!ws || ws.readyState !== ws.OPEN) return;
    var now = Date.now();
    // ping (only with a real session - "session 0" would start a new login)
    if (session > 0) {
        try {
            ws.send('{"session":' + session + "}");
        } catch (e) {
            /* close handler will clean up */
        }
    }
    // watchdogs: any of these means the link is dead even if the socket looks open
    if (now - lastMessageAt > WATCHDOG_TIMEOUT_MS) {
        dropConnection(
            "Watchdog: no response from grandMA2 for " +
                Math.round((now - lastMessageAt) / 1000) +
                "s, reconnecting"
        );
    } else if (!loggedIn && now - openedAt > LOGIN_TIMEOUT_MS) {
        dropConnection("Watchdog: login to grandMA2 did not complete, reconnecting");
    } else if (loggedIn && now - lastPlaybacksAt > PLAYBACKS_TIMEOUT_MS) {
        dropConnection(
            "Watchdog: grandMA2 stopped sending executor data (session lost?), reconnecting"
        );
    }
}

function stopHeartbeat() {
    if (heartbeatHandle) {
        clearInterval(heartbeatHandle);
        heartbeatHandle = null;
    }
}

function resetSession() {
    stopHeartbeat();
    if (intervalHandle) {
        clearInterval(intervalHandle);
        intervalHandle = null;
    }
    if (connectTimer) {
        clearTimeout(connectTimer);
        connectTimer = null;
    }
    interval_on = 0;
    session = 0;
    request = 0;
    loggedIn = false;
}

function connect() {
    if (shuttingDown) return;

    // reset session/state so the reconnected client re-runs login
    resetSession();

    var ws;
    try {
        ws = new W3CWebSocket(MA2_URL);
    } catch (e) {
        log("Cannot create connection to " + MA2_URL + ": " + (e && e.message));
        scheduleReconnect();
        return;
    }
    client = ws;
    attachHandlers(ws);
    connectTimer = setTimeout(function () {
        connectTimer = null;
        if (client === ws && ws.readyState === ws.CONNECTING) {
            dropConnection("grandMA2 not reachable at " + MA2_URL + " (timeout)");
        }
    }, CONNECT_TIMEOUT_MS);
}

// Every handler checks that its socket is still the current one, so a late
// event from an old, already dropped socket cannot tear down the new link.
function attachHandlers(ws) {
    ws.onerror = function () {
        if (ws === client) log("Connection Error");
        // onclose fires next; reconnect is scheduled there
    };

    ws.onopen = function () {
        if (ws !== client) return;
        if (connectTimer) {
            clearTimeout(connectTimer);
            connectTimer = null;
        }
        log("WebSocket Client Connected");
        openedAt = Date.now();
        startHeartbeat();
    };

    ws.onclose = function () {
        if (ws !== client) return;
        log("Client Closed");
        client = null;
        connectionLost();
    };

    ws.onmessage = function (e) {
        if (ws !== client) return;
        try {
            onMessage(e);
        } catch (err) {
            // one malformed frame must not take the whole link down
            console.error(
                "Error handling grandMA2 message:",
                err && err.stack ? err.stack : err
            );
        }
    };
}

// Drop the current socket right away instead of waiting for the close
// handshake, which can hang for a long time on a dead TCP link.
function dropConnection(reason, minDelayMs) {
    if (reason) log(reason);
    if (minDelayMs) nextReconnectMinMs = minDelayMs;
    var ws = client;
    client = null;
    if (ws) {
        var noop = function () {};
        ws.onopen = noop;
        ws.onmessage = noop;
        ws.onclose = noop;
        ws.onerror = noop;
        try { ws.close(); } catch (e) {}
    }
    connectionLost();
}

function connectionLost() {
    resetSession();
    if (shuttingDown) return;
    // visible feedback that we lost the link; forget the LED cache so
    // everything is repainted once we are back
    clearLeds();
    resetLedCache();
    scheduleReconnect();
}

function onMessage(e) {
    lastMessageAt = Date.now();

    if (typeof e.data === "string") {
        obj = JSON.parse(e.data);

        if (obj.status == "server ready") {
            console.log("SERVER READY");
            client.send('{"session":0}');
        }

        if (obj.responseType == "connections_limit_reached") {
            // often only temporary: right after a reconnect the desk may still hold
            // our old session for a moment
            dropConnection(
                "grandMA2 web remote connection limit reached. Free a slot in Setup -> Console -> Global Settings. Retrying ...",
                RECONNECT_SLOW_MS
            );
            return;
        }
        if (obj.forceLogin == true) {
            console.log("LOGIN ...");
            session = obj.session;
            client.send(
                '{"requestType":"login","username":"apcmini","password":"2c18e486683a3db1e645ad8523223b72","session":' +
                    session +
                    ',"maxRequests":10}'
            );
        }

        if (obj.session == 0) {
            if (loggedIn) {
                dropConnection("grandMA2 dropped our session, logging in again");
                return;
            }
            console.log("CONNECTION ERROR");
            client.send('{"session":' + session + "}");
        }

        if (obj.session) {
            if (obj.session == -1) {
                dropConnection(
                    'Please turn on Web Remote, and set Web Remote password to "remote". Retrying ...',
                    RECONNECT_SLOW_MS
                );
                return;
            } else {
                session = obj.session;
            }
        }

        if (obj.text) {
            console.log(obj.text);
            text = obj.text;
        }

        if (obj.responseType == "login" && obj.result == true) {
            loggedIn = true;
            reconnectAttempts = 0;
            lastPlaybacksAt = Date.now();
            if (interval_on == 0) {
                interval_on = 1;
                intervalHandle = setInterval(interval, 100); //80
            }
            console.log("...LOGGED");
            console.log("SESSION " + session);
        }

        if (obj.responseType == "login" && obj.result == false) {
            console.log("...LOGIN ERROR");
            console.log("SESSION " + session);
            dropConnection(
                'Login refused - check user "apcmini" / password "remote" on the desk. Retrying ...',
                RECONNECT_SLOW_MS
            );
            return;
        }
        if (obj.responseType == "presetTypeList") {
            //console.log("Preset Type List");
        }

        if (obj.responseType == "presetTypes") {
            //console.log("Preset Types");
        }

        if (obj.responseType == "getdata") {
            //console.log("Get Data");
        }

        if (obj.responseType == "playbacks") {
            lastPlaybacksAt = Date.now();
          try {

            if (obj.responseSubType == 3) {//Button LED
                if (wing == 1) {
                    var j = 56;
                    var l = 0;
                    for (var k = 0; k < 6; k++) {

                        for (var i = 0; i < 5; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l++;
                        for (var i = 0; i < 3; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l = l + 2;
                        j = j - 16;
                    }
                } else if (wing == 2) {
                    var j = 56;
                    var l = 1;
                    for (var k = 0; k < 6; k++) {

                        for (var i = 2; i < 5; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l++;
                        for (var i = 0; i < 5; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l = l + 2;
                        j = j - 16;
                    }

                } else if (wing == 3) {
                    var j = 56;
                    var l = 0;
                    for (var k = 0; k < 6; k++) {

                        for (var i = 0; i < 5; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l++;
                        for (var i = 0; i < 3; i++) {
                            var m = 3;
                            if (obj.itemGroups[0].items[l][i].isRun == 1) {
                                m = 1 + blackout;
                            } else if ((obj.itemGroups[0].items[l][i].i.c) == "#000000") {
                                m = 0
                            } else {
                                m = 5;
                            }

                            if (ledmatrix[j] != m) {
                                ledmatrix[j] = m;
                                output.send('noteon', { note: j, velocity: m, channel: 0 });
                            }
                            j++;
                        }
                        l++;
                        j = j - 16;
                    }
                }
            }

            if (obj.responseSubType == 2) {//Fader LED
                if (wing == 1) {
                    j = 0;
                    for (var i = 0; i < 5; i++) {
                        m = 0;

                        if ((obj.itemGroups[0].items[0][i].i.c) != "#000000") {
                            m = 3;
                        }
                        if (i == 0 && wing == 1 && pageIndex2 == 0) {
                            m = 3;
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[0][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[0][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }

                        j++;
                    }

                    for (var i = 0; i < 3; i++) {
                        if ((obj.itemGroups[0].items[1][i].i.c) == "#000000") {
                            m = 0;
                        } else {
                            m = 3
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }
                        j++;
                    }
                } else if (wing == 2) {
                    j = 0;
                    for (var i = 2; i < 5; i++) {
                        m = 0;

                        if ((obj.itemGroups[0].items[1][i].i.c) != "#000000") {
                            m = 3;
                        }
                        if (i == 0 && wing == 1 && pageIndex2 == 0) {
                            m = 3;
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }

                        j++;
                    }

                    for (var i = 0; i < 5; i++) {
                        if ((obj.itemGroups[0].items[2][i].i.c) == "#000000") {
                            m = 0;
                        } else {
                            m = 3
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[2][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[2][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }
                        j++;
                    }
                } else if (wing == 3) {
                    j = 0;
                    for (var i = 0; i < 5; i++) {
                        m = 0;

                        if ((obj.itemGroups[0].items[0][i].i.c) != "#000000") {
                            m = 3;
                        }
                        if (i == 0 && wing == 1 && pageIndex2 == 0) {
                            m = 3;
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[0][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[0][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }

                        j++;
                    }

                    for (var i = 0; i < 3; i++) {
                        if ((obj.itemGroups[0].items[1][i].i.c) == "#000000") {
                            m = 0;
                        } else {
                            m = 3
                        }
                        if (ledmatrix[j + 8] != m) {
                            ledmatrix[j + 8] = m;
                            output.send('noteon', { note: j + 8, velocity: m, channel: 0 });
                        }

                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j] != m) {
                            ledmatrix[j] = m;
                            output.send('noteon', { note: j, velocity: m, channel: 0 });
                        }

                        m = 0;
                        if (obj.itemGroups[0].items[1][i].isRun) {
                            m = 1 + blackout;
                        }

                        if (ledmatrix[j + 64] != m) {
                            ledmatrix[j + 64] = m;
                            output.send('noteon', { note: j + 64, velocity: m, channel: 0 });
                        }
                        j++;
                    }
                }
            }
          } catch (err) {
            console.warn('playbacks parse error:', err && err.message);
          }
        }
    }
}

function logStatus() {
    var now = Date.now();
    var ma = loggedIn
        ? "logged in, session " + session + ", last data " + Math.round((now - lastPlaybacksAt) / 1000) + "s ago"
        : client
        ? "connecting"
        : "offline, retrying";
    var apc = midiReady
        ? "connected, last key " +
            (lastMidiInAt ? Math.round((now - lastMidiInAt) / 1000) + "s ago" : "never") +
            ", " + Math.round(midiSendCount / (STATUS_INTERVAL_MS / 60000)) + " LED msgs/min"
        : "not connected";
    midiSendCount = 0;
    log("[status] grandMA2: " + ma + " | APC mini: " + apc);
}

// kick off: open the APC mini (or wait for it), then connect to the desk
console.log("Connecting to midi device " + midi_in);
console.log(" ");
if (openMidi()) {
    initPads(true);
    midiOpenedOnce = true;
} else {
    log(
        'APC mini "' + midi_in + '" not found - waiting for it (plug it in or check midi_in/midi_out in the config) ...'
    );
}
setInterval(midiWatch, MIDI_POLL_MS);
setInterval(logStatus, STATUS_INTERVAL_MS);

console.log("Connecting to grandMA2 ...");
connect();


function shutdown(signal) {
    shuttingDown = true;
    if (reconnectTimer) clearTimeout(reconnectTimer);
    interval_on = 0;
    stopHeartbeat();
    if (intervalHandle) {
        clearInterval(intervalHandle);
        intervalHandle = null;
    }
    console.log(signal + ' -> shutting down');
    try { midiclear(); } catch (e) {}
    try {
        if (client && client.readyState === client.OPEN) {
            client.send('{"requestType":"close","session":' + session + ',"maxRequests":0}');
        }
    } catch (e) {}
    try { if (client) client.close(); } catch (e) {}
    closeMidi();
    process.exit(0);
}

process.on('SIGINT', function () { shutdown('SIGINT'); });
process.on('SIGHUP', function () { shutdown('SIGHUP'); });
process.on('SIGTERM', function () { shutdown('SIGTERM'); });

process.on('uncaughtException', function (err) {
    console.error('Uncaught exception:', err && err.stack ? err.stack : err);
    // do not exit; reconnect logic handles disconnects, and crashing here
    // would leave the LEDs stuck on the pad
});
