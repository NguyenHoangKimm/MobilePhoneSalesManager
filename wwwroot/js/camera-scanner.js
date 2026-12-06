(() => {
    const FORMATS = ['code_128', 'code_39', 'ean_13', 'ean_8', 'upc_a', 'upc_e', 'qr_code', 'itf', 'codabar', 'data_matrix'];
    let modal = null;
    let video = null;
    let statusEl = null;
    let resultBox = null;
    let cameraSelect = null;
    let stream = null;
    let rafId = 0;
    let activeTrigger = null;
    let detector = null;
    let html5QrInstance = null;
    let scanning = false;

    function beep() {
        try {
            const ctx = new (window.AudioContext || window.webkitAudioContext)();
            const osc = ctx.createOscillator();
            const gain = ctx.createGain();
            osc.type = 'sine';
            osc.frequency.value = 1046.5;
            gain.gain.value = 0.08;
            osc.connect(gain);
            gain.connect(ctx.destination);
            osc.start();
            setTimeout(() => { osc.stop(); ctx.close(); }, 110);
        } catch (_) {}
    }

    function ensureModal() {
        if (modal) return modal;
        modal = document.createElement('dialog');
        modal.id = 'cameraScannerModal';
        modal.className = 'camera-scanner-modal';
        modal.innerHTML = `
            <div class="camera-scanner-head">
                <div>
                    <small>Camera nhận diện mã vạch &amp; QR</small>
                    <h2><i class="fa-solid fa-camera" aria-hidden="true"></i> Quét mã thiết bị (IMEI / Serial)</h2>
                </div>
                <button type="button" class="admin-icon-btn" data-cam-close aria-label="Đóng camera"><i class="fa-solid fa-xmark" aria-hidden="true"></i></button>
            </div>
            <div class="camera-scanner-stage">
                <video id="cameraScannerVideo" playsinline autoplay muted></video>
                <div id="cameraScannerFallbackMount" hidden></div>
                <div class="camera-scanner-reticle" aria-hidden="true"><span></span></div>
            </div>
            <p class="camera-scanner-status" data-cam-status role="status">Đang khởi động camera…</p>
            <div class="camera-scanner-device" data-cam-device hidden></div>
            <div class="camera-scanner-controls">
                <select data-cam-select class="form-select" aria-label="Chọn camera" hidden></select>
                <label class="btn-saas btn-saas-secondary camera-upload-label">
                    <i class="fa-regular fa-image" aria-hidden="true"></i> Quét từ ảnh
                    <input type="file" accept="image/*" data-cam-file hidden />
                </label>
                <button type="button" class="btn-saas btn-saas-secondary" data-cam-close>Đóng</button>
            </div>
        `;
        document.body.appendChild(modal);

        video = modal.querySelector('#cameraScannerVideo');
        statusEl = modal.querySelector('[data-cam-status]');
        resultBox = modal.querySelector('[data-cam-device]');
        cameraSelect = modal.querySelector('[data-cam-select]');

        modal.querySelectorAll('[data-cam-close]').forEach(btn => btn.addEventListener('click', closeScanner));
        modal.addEventListener('cancel', (e) => { e.preventDefault(); closeScanner(); });
        cameraSelect.addEventListener('change', () => startCamera(cameraSelect.value));
        modal.querySelector('[data-cam-file]').addEventListener('change', handleImageUpload);
        return modal;
    }

    function setStatus(text, kind = 'info') {
        if (!statusEl) return;
        statusEl.textContent = text;
        statusEl.dataset.kind = kind;
    }

    async function loadFallbackLibrary() {
        if (window.Html5Qrcode) return true;
        return new Promise(resolve => {
            const script = document.createElement('script');
            script.src = 'https://cdn.jsdelivr.net/npm/html5-qrcode@2.3.8/html5-qrcode.min.js';
            script.onload = () => resolve(Boolean(window.Html5Qrcode));
            script.onerror = () => resolve(false);
            document.head.appendChild(script);
        });
    }

    async function populateCameras() {
        if (!navigator.mediaDevices?.enumerateDevices) return;
        try {
            const devices = (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === 'videoinput');
            if (devices.length > 1) {
                cameraSelect.innerHTML = devices.map((d, idx) =>
                    `<option value="${d.deviceId}">${d.label || `Camera ${idx + 1}`}</option>`
                ).join('');
                cameraSelect.hidden = false;
            } else {
                cameraSelect.hidden = true;
            }
        } catch (_) {
            cameraSelect.hidden = true;
        }
    }

    function stopStream() {
        scanning = false;
        if (rafId) { cancelAnimationFrame(rafId); rafId = 0; }
        if (stream) {
            stream.getTracks().forEach(t => t.stop());
            stream = null;
        }
        if (video) video.srcObject = null;
        if (html5QrInstance) {
            try { html5QrInstance.stop().catch(() => {}); } catch (_) {}
            html5QrInstance = null;
        }
    }

    function closeScanner() {
        stopStream();
        if (modal?.open) modal.close();
    }

    async function handleDecoded(rawCode) {
        const code = String(rawCode || '').trim();
        if (!code || !scanning) return;
        scanning = false;
        beep();
        setStatus(`Đã quét được mã: ${code}`, 'success');

        const targetSel = activeTrigger?.dataset.cameraScanTarget;
        const action = activeTrigger?.dataset.cameraScanAction || 'fill';
        const lookupUrl = activeTrigger?.dataset.cameraLookupUrl;

        if (targetSel) {
            const input = document.querySelector(targetSel);
            if (input) {
                input.value = code;
                input.dispatchEvent(new Event('input', { bubbles: true }));
                input.dispatchEvent(new Event('change', { bubbles: true }));
            }
        }

        if (action === 'pos') {
            closeScanner();
            const posBtn = document.querySelector('[data-pos-scan-button]');
            posBtn?.click();
            return;
        }

        if (action === 'coupon') {
            closeScanner();
            const applyBtn = document.querySelector('[data-coupon-apply]');
            applyBtn?.click();
            return;
        }

        if (action === 'lookup' && lookupUrl) {
            stopStream();
            await showDeviceInfo(lookupUrl, code);
            return;
        }

        // Default 'fill': close cleanly after brief confirmation
        setTimeout(() => closeScanner(), 350);
    }

    async function showDeviceInfo(lookupUrl, code) {
        if (!resultBox) return;
        resultBox.hidden = false;
        resultBox.innerHTML = `<p style="margin:0;font-size:13px;">Đang tra cứu thông tin thiết bị <b>${escapeHtml(code)}</b>…</p>`;
        try {
            const url = new URL(lookupUrl, location.href);
            url.searchParams.set('code', code);
            const res = await fetch(url, { headers: { Accept: 'application/json' }, cache: 'no-store' });
            const data = await res.json().catch(() => ({}));
            if (!res.ok) {
                resultBox.innerHTML = `<div class="camera-device-card is-error"><b>Mã ${escapeHtml(code)} chưa đăng ký trong hệ thống</b><p>${escapeHtml(data.error || 'Bạn có thể dùng mã này để đăng ký máy mới trong kho.')}</p></div>`;
                return;
            }
            const badgeClass = data.status === 'Available' ? '' : data.status === 'Reserved' ? 'is-low' : 'is-empty';
            const refHtml = data.referenceUrl
                ? `<a href="${escapeHtml(data.referenceUrl)}" class="admin-row-link" style="margin-top:8px;">Xem giao dịch ${escapeHtml(data.reference || '')}</a>`
                : '';
            resultBox.innerHTML = `
                <div class="camera-device-card">
                    <div class="camera-device-top">
                        <b>${escapeHtml(data.productName || data.productId || 'Thiết bị')}</b>
                        <span class="inventory-stock ${badgeClass}">${escapeHtml(data.statusLabel || data.status || '')}</span>
                    </div>
                    <p>IMEI/Serial: <code>${escapeHtml(data.code || code)}</code> · Mã SP: <code>${escapeHtml(data.productId || '')}</code></p>
                    ${refHtml}
                </div>
            `;
        } catch {
            resultBox.innerHTML = `<div class="camera-device-card is-error"><b>Lỗi kết nối khi tra cứu mã ${escapeHtml(code)}</b></div>`;
        }
    }

    function escapeHtml(s) {
        return String(s ?? '').replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
    }

    async function detectLoop() {
        if (!scanning || !detector || !video) return;
        try {
            if (video.readyState >= 2) {
                const codes = await detector.detect(video);
                if (codes && codes.length > 0 && codes[0].rawValue) {
                    await handleDecoded(codes[0].rawValue);
                    return;
                }
            }
        } catch (_) {}
        if (scanning) rafId = requestAnimationFrame(detectLoop);
    }

    async function startCamera(deviceId = '') {
        stopStream();
        if (resultBox) { resultBox.hidden = true; resultBox.innerHTML = ''; }
        const fallbackMount = modal.querySelector('#cameraScannerFallbackMount');
        fallbackMount.hidden = true;
        fallbackMount.innerHTML = '';
        video.hidden = false;

        if (!navigator.mediaDevices?.getUserMedia) {
            setStatus('Trình duyệt chưa hỗ trợ truy cập camera (hoặc cần chạy trên localhost/HTTPS). Bạn có thể dùng nút "Quét từ ảnh".', 'error');
            return;
        }

        // Engine 1: Native BarcodeDetector (Chrome / Edge / Android)
        if ('BarcodeDetector' in window) {
            try {
                detector = new window.BarcodeDetector({ formats: FORMATS });
                const constraints = {
                    video: deviceId
                        ? { deviceId: { exact: deviceId } }
                        : { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 720 } }
                };
                stream = await navigator.mediaDevices.getUserMedia(constraints);
                video.srcObject = stream;
                await video.play();
                await populateCameras();
                scanning = true;
                setStatus('Đưa mã vạch IMEI / Serial hoặc mã QR vào giữa khung xanh…', 'info');
                detectLoop();
                return;
            } catch (err) {
                setStatus(`Không mở được camera: ${err.message || 'Vui lòng cấp quyền camera hoặc dùng nút Quét từ ảnh.'}`, 'error');
                return;
            }
        }

        // Engine 2: Fallback html5-qrcode for Firefox / Safari
        setStatus('Đang tải bộ giải mã dự phòng cho trình duyệt…', 'info');
        const loaded = await loadFallbackLibrary();
        if (!loaded) {
            setStatus('Trình duyệt không hỗ trợ BarcodeDetector và không tải được thư viện dự phòng. Hãy dùng Chrome/Edge hoặc nhập mã thủ công.', 'error');
            return;
        }
        try {
            video.hidden = true;
            fallbackMount.hidden = false;
            html5QrInstance = new window.Html5Qrcode('cameraScannerFallbackMount');
            scanning = true;
            await html5QrInstance.start(
                deviceId || { facingMode: 'environment' },
                { fps: 10, qrbox: { width: 260, height: 140 } },
                decodedText => handleDecoded(decodedText),
                () => {}
            );
            setStatus('Đưa mã vạch IMEI / Serial hoặc mã QR vào khung…', 'info');
        } catch (err) {
            setStatus(`Không khởi động được camera: ${err?.message || err}`, 'error');
        }
    }

    async function handleImageUpload(event) {
        const file = event.target.files?.[0];
        event.target.value = '';
        if (!file) return;
        setStatus('Đang đọc mã từ ảnh…', 'info');
        scanning = true;

        try {
            if ('BarcodeDetector' in window) {
                const imgBitmap = await createImageBitmap(file);
                const det = new window.BarcodeDetector({ formats: FORMATS });
                const codes = await det.detect(imgBitmap);
                if (codes?.length && codes[0].rawValue) {
                    await handleDecoded(codes[0].rawValue);
                    return;
                }
            }
            const loaded = await loadFallbackLibrary();
            if (loaded) {
                const tempId = 'cameraScannerImageTemp';
                let temp = document.getElementById(tempId);
                if (!temp) {
                    temp = document.createElement('div');
                    temp.id = tempId;
                    temp.hidden = true;
                    document.body.appendChild(temp);
                }
                const qr = new window.Html5Qrcode(tempId);
                const decoded = await qr.scanFile(file, false);
                if (decoded) {
                    await handleDecoded(decoded);
                    return;
                }
            }
            scanning = false;
            setStatus('Không nhận diện được mã vạch/QR rõ nét trong ảnh này. Hãy chụp gần và đủ sáng hơn.', 'error');
        } catch {
            scanning = false;
            setStatus('Không tìm thấy mã vạch/QR hợp lệ trong ảnh đã chọn.', 'error');
        }
    }

    document.addEventListener('click', (event) => {
        const trigger = event.target instanceof Element ? event.target.closest('[data-camera-scan-trigger]') : null;
        if (!trigger) return;
        event.preventDefault();
        activeTrigger = trigger;
        ensureModal();
        if (!modal.open) modal.showModal();
        startCamera();
    });
})();
