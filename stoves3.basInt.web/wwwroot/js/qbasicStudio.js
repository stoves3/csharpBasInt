window.qbasicStudio = {
    _audioCtx: null,

    ensureAudio: function () {
        if (!this._audioCtx) {
            const Ctx = window.AudioContext || window.webkitAudioContext;
            if (Ctx) {
                this._audioCtx = new Ctx();
            }
        }
        if (this._audioCtx && this._audioCtx.state === 'suspended') {
            this._audioCtx.resume().catch(() => {});
        }
        return this._audioCtx;
    },

    playPcSpeakerTone: function (freqHz, durationMs, volume) {
        try {
            if (!freqHz || freqHz < 37 || durationMs <= 0) return;
            const ctx = this.ensureAudio();
            if (!ctx) return;

            const osc = ctx.createOscillator();
            const gain = ctx.createGain();
            osc.type = 'square';
            osc.frequency.setValueAtTime(freqHz, ctx.currentTime);

            const vol = Math.max(0.01, Math.min(0.6, volume || 0.2));
            const now = ctx.currentTime;
            const durSec = durationMs / 1000.0;

            gain.gain.setValueAtTime(0.001, now);
            gain.gain.linearRampToValueAtTime(vol, now + 0.004);
            gain.gain.setValueAtTime(vol, now + Math.max(0.005, durSec - 0.008));
            gain.gain.linearRampToValueAtTime(0.0001, now + durSec);

            osc.connect(gain);
            gain.connect(ctx.destination);

            osc.start(now);
            osc.stop(now + durSec + 0.01);
        } catch (e) {
            // AudioContext may wait for user interaction
        }
    },

    focusElement: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) el.focus();
    },

    scrollLineIntoView: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) {
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        }
    },

    triggerDownload: function (url) {
        const a = document.createElement('a');
        a.href = url;
        a.download = '';
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
    }
};
