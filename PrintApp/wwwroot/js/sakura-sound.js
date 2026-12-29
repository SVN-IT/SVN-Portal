// Âm thanh PASS/FAIL dùng chung cho các trang scan/check (Web Audio API — không cần file mp3,
// không phụ thuộc mạng). AudioContext chỉ được tạo khi gọi lần đầu (sau khi đã có tương tác
// người dùng như gõ phím/scan — tránh bị trình duyệt chặn autoplay).
(function () {
    let ctx = null;
    let master = null; // GainNode + Compressor chung — cho phép đẩy gain từng tone lên cao mà
                        // không bị vỡ tiếng (compressor tự nén đỉnh xuống an toàn).
    function getCtx() {
        if (!ctx) {
            ctx = new (window.AudioContext || window.webkitAudioContext)();
            // Compressor chỉnh thành limiter (threshold thấp, ratio cao, knee=0, attack cực nhanh)
            // để có thể đẩy gain đầu vào (master) lên rất cao mà đỉnh sóng vẫn bị nén phẳng lại an
            // toàn ở gần 0dB — tối đa hoá độ to cảm nhận được (loudness) thay vì để vỡ tiếng.
            const comp = ctx.createDynamicsCompressor();
            comp.threshold.setValueAtTime(-24, ctx.currentTime);
            comp.knee.setValueAtTime(0, ctx.currentTime);
            comp.ratio.setValueAtTime(20, ctx.currentTime);
            comp.attack.setValueAtTime(0.001, ctx.currentTime);
            comp.release.setValueAtTime(0.1, ctx.currentTime);
            master = ctx.createGain();
            master.gain.setValueAtTime(3.5, ctx.currentTime); // đẩy loa max — limiter ở trên lo phần chặn vỡ tiếng
            master.connect(comp);
            comp.connect(ctx.destination);
        }
        if (ctx.state === 'suspended') ctx.resume();
        return ctx;
    }

    function tone(c, freq, startTime, duration, type, gainPeak) {
        const osc = c.createOscillator();
        const gain = c.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(freq, startTime);
        gain.gain.setValueAtTime(0, startTime);
        gain.gain.linearRampToValueAtTime(gainPeak, startTime + 0.01);
        gain.gain.exponentialRampToValueAtTime(0.001, startTime + duration);
        osc.connect(gain);
        gain.connect(master);
        osc.start(startTime);
        osc.stop(startTime + duration);
    }

    // "Ting ting" — 2 tiếng chuông cao dần, báo PASS. Mỗi tiếng có thêm bè quãng 8 (x2 tần số,
    // gain nhỏ hơn) để dày và to hơn, giống tiếng chuông thật có bồi âm.
    function playPass() {
        try {
            const c = getCtx();
            const now = c.currentTime;
            tone(c, 1568, now, 0.16, 'sine', 1.0);          // G6
            tone(c, 3136, now, 0.12, 'sine', 0.6);          // bồi âm quãng 8
            tone(c, 2093, now + 0.13, 0.2, 'sine', 1.0);    // C7
            tone(c, 4186, now + 0.13, 0.14, 'sine', 0.6);   // bồi âm quãng 8
        } catch { /* trình duyệt chặn audio hoặc không hỗ trợ — bỏ qua, không chặn luồng chính */ }
    }

    // "Téo" — buzz tụt tông, báo FAIL. Thêm bè trầm hơn 1 quãng 8 để dày tiếng hơn.
    function playFail() {
        try {
            const c = getCtx();
            const now = c.currentTime;
            [{ f0: 340, f1: 90, peak: 1.0 }, { f0: 170, f1: 45, peak: 0.7 }].forEach(({ f0, f1, peak }) => {
                const osc = c.createOscillator();
                const gain = c.createGain();
                osc.type = 'sawtooth';
                osc.frequency.setValueAtTime(f0, now);
                osc.frequency.exponentialRampToValueAtTime(f1, now + 0.35);
                gain.gain.setValueAtTime(0, now);
                gain.gain.linearRampToValueAtTime(peak, now + 0.02);
                gain.gain.exponentialRampToValueAtTime(0.001, now + 0.42);
                osc.connect(gain);
                gain.connect(master);
                osc.start(now);
                osc.stop(now + 0.42);
            });
        } catch { /* ignore */ }
    }

    window.SakuraSound = { playPass, playFail };
})();
