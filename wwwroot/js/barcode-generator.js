(() => {
    // ISO/IEC 15417 Code 128B encoding table (values 0..106)
    const PATTERNS = [
        '212222','222122','222221','121223','121322','131222','122213','122312','132212','221213',
        '221312','231212','112232','122132','122231','113222','123122','123221','223211','221132',
        '221231','213212','223112','312131','311222','321122','321221','312212','322112','322211',
        '212123','212321','232121','111323','131123','131321','112313','132113','132311','211313',
        '231113','231311','112133','112331','132131','113123','113321','133121','313121','211331',
        '231131','213113','213311','213131','311123','311321','331121','312113','312311','332111',
        '314111','221411','431111','111224','111422','121124','121421','141122','141221','112214',
        '112412','122114','122411','142112','142211','241211','221114','413111','241112','134111',
        '111242','121142','121241','114212','124112','124211','411212','421112','421211','212141',
        '214121','412121','111143','111341','131141','114113','114311','411113','411311','113141',
        '114131','311141','411131','211412','211214','211232','2331112'
    ];

    function encodeCode128B(raw) {
        const text = String(raw || '').replace(/[^\x20-\x7E]/g, '');
        if (!text) return null;
        const codes = [104]; // Start Code B
        let checksum = 104;
        for (let i = 0; i < text.length; i++) {
            const val = text.charCodeAt(i) - 32;
            codes.push(val);
            checksum += val * (i + 1);
        }
        codes.push(checksum % 103);
        codes.push(106); // Stop
        return { text, pattern: codes.map(c => PATTERNS[c]).join('') };
    }

    function createBarcodeSvg(raw, options = {}) {
        const encoded = encodeCode128B(raw);
        if (!encoded) return '';
        const moduleW = options.moduleWidth || 2;
        const barH = options.height || 52;
        const quiet = options.quietZone || 10;
        const showText = options.showText !== false;
        const textH = showText ? 18 : 0;

        let totalModules = 0;
        for (const ch of encoded.pattern) totalModules += Number(ch);
        const width = (totalModules + quiet * 2) * moduleW;
        const height = barH + textH + 10;

        let x = quiet * moduleW;
        const rects = [];
        for (let i = 0; i < encoded.pattern.length; i++) {
            const w = Number(encoded.pattern[i]) * moduleW;
            if (i % 2 === 0) {
                rects.push(`<rect x="${x}" y="5" width="${w}" height="${barH}" fill="#0F172A"/>`);
            }
            x += w;
        }

        const safeText = encoded.text.replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
        const label = showText
            ? `<text x="${width / 2}" y="${barH + 20}" text-anchor="middle" font-family="Fira Code, Consolas, monospace" font-size="12" font-weight="600" fill="#0F172A">${safeText}</text>`
            : '';

        return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}" width="${width}" height="${height}" role="img" aria-label="Mã vạch ${safeText}"><rect width="100%" height="100%" rx="6" fill="#FFFFFF"/>${rects.join('')}${label}</svg>`;
    }

    function renderAll(scope = document) {
        scope.querySelectorAll('[data-barcode]').forEach(el => {
            const code = el.dataset.barcode;
            if (!code) return;
            const height = Number(el.dataset.barcodeHeight) || 44;
            const showText = el.dataset.barcodeText !== 'false';
            el.innerHTML = createBarcodeSvg(code, { height, showText, moduleWidth: 1.8 });
        });
    }

    let modal = null;
    function ensureBarcodeModal() {
        if (modal) return modal;
        modal = document.createElement('dialog');
        modal.id = 'barcodePreviewModal';
        modal.className = 'camera-scanner-modal barcode-preview-modal';
        modal.innerHTML = `
            <div class="camera-scanner-head">
                <div>
                    <small data-bc-subtitle>Tem mã vạch chuẩn Code 128B</small>
                    <h2 data-bc-title>Mã vạch</h2>
                </div>
                <button type="button" class="admin-icon-btn" data-bc-close aria-label="Đóng"><i class="fa-solid fa-xmark" aria-hidden="true"></i></button>
            </div>
            <div class="barcode-modal-stage" data-bc-svg></div>
            <p class="camera-scanner-status" style="margin-top:10px;">Đưa camera hoặc máy quét mã vạch lại gần màn hình này để quét trực tiếp.</p>
            <div class="camera-scanner-controls">
                <button type="button" class="btn-saas btn-saas-primary" data-bc-download><i class="fa-solid fa-download" aria-hidden="true"></i> Tải ảnh PNG</button>
                <button type="button" class="btn-saas btn-saas-secondary" data-bc-print><i class="fa-solid fa-print" aria-hidden="true"></i> In tem</button>
                <button type="button" class="btn-saas btn-saas-secondary" data-bc-close>Đóng</button>
            </div>
        `;
        document.body.appendChild(modal);
        modal.querySelectorAll('[data-bc-close]').forEach(b => b.addEventListener('click', () => modal.close()));
        modal.querySelector('[data-bc-download]').addEventListener('click', downloadCurrentPng);
        modal.querySelector('[data-bc-print]').addEventListener('click', printCurrentLabel);
        return modal;
    }

    let currentCode = '';
    let currentTitle = '';
    function openBarcodeModal(code, title) {
        currentCode = code;
        currentTitle = title || code;
        const m = ensureBarcodeModal();
        m.querySelector('[data-bc-title]').textContent = currentTitle;
        m.querySelector('[data-bc-subtitle]').textContent = `Chuẩn Code 128B · Mã: ${code}`;
        m.querySelector('[data-bc-svg]').innerHTML = createBarcodeSvg(code, { height: 78, moduleWidth: 2.4, quietZone: 14, showText: true });
        if (!m.open) m.showModal();
    }

    function downloadCurrentPng() {
        const svgEl = modal?.querySelector('[data-bc-svg] svg');
        if (!svgEl) return;
        const xml = new XMLSerializer().serializeToString(svgEl);
        const img = new Image();
        img.onload = () => {
            const canvas = document.createElement('canvas');
            canvas.width = img.width * 2;
            canvas.height = img.height * 2;
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#FFFFFF';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            ctx.scale(2, 2);
            ctx.drawImage(img, 0, 0);
            const a = document.createElement('a');
            a.download = `barcode_${currentCode}.png`;
            a.href = canvas.toDataURL('image/png');
            a.click();
        };
        img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(xml);
    }

    function printCurrentLabel() {
        const svgHtml = modal?.querySelector('[data-bc-svg]')?.innerHTML || '';
        const w = window.open('', '_blank', 'width=460,height=320');
        if (!w) return;
        w.document.write(`<!DOCTYPE html><html><head><meta charset="utf-8"><title>In tem ${currentCode}</title><style>body{font-family:Inter,sans-serif;display:grid;place-items:center;min-height:90vh;margin:0;text-align:center}h3{margin:0 0 10px;font-size:15px}svg{max-width:95vw;height:auto}</style></head><body><div><h3>${currentTitle}</h3>${svgHtml}</div><script>window.onload=function(){window.print();}</script></body></html>`);
        w.document.close();
    }

    document.addEventListener('click', (event) => {
        const trigger = event.target instanceof Element ? event.target.closest('[data-barcode-preview]') : null;
        if (!trigger) return;
        event.preventDefault();
        const code = trigger.dataset.barcodePreview;
        if (!code) return;
        openBarcodeModal(code, trigger.dataset.barcodeTitle || code);
    });

    window.PhoneStoreBarcode = { renderAll, createBarcodeSvg, openBarcodeModal };
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', () => renderAll());
    else renderAll();
})();
