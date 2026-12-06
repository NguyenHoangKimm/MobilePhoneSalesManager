document.addEventListener('DOMContentLoaded', function () {
    const detail = document.querySelector('[data-product-detail]');
    if (!detail) return;

    let variants = [];
    try {
        variants = JSON.parse(document.getElementById('product-variant-data')?.textContent || '[]');
    } catch {
        variants = [];
    }

    let activeProduct = variants.find(product => product.productId === detail.dataset.productId) || variants[0] || null;
    let selection = activeProduct ? {
        condition: activeProduct.conditionValue,
        storage: activeProduct.storage,
        color: activeProduct.color,
        warranty: String(activeProduct.warrantyMonths)
    } : null;
    const formatPrice = value => new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 }).format(Number(value) || 0) + ' ₫';
    const reviewableIds = new Set(JSON.parse(document.getElementById('product-review-eligibility')?.textContent || '[]').map(id => id.toUpperCase()));
    function updateReviewEligibility(productId, valid = true) {
        const form = detail.querySelector('[data-review-form]'), gate = detail.querySelector('[data-review-gate]');
        const allowed = valid && reviewableIds.has(productId.toUpperCase());
        if (form) {
            form.hidden = !allowed;
            form.querySelectorAll('select, textarea, button').forEach(control => { control.disabled = !allowed; });
        }
        if (gate) gate.hidden = allowed;
    }

    function setText(selector, value) {
        const node = detail.querySelector(selector);
        if (node) node.textContent = value == null ? '' : String(value);
    }

    function updatePromotions(productId, valid = true) {
        const section = detail.querySelector('[data-product-promotions]');
        if (!section) return;
        let count = 0;
        section.querySelectorAll('[data-promotion-products]').forEach(card => {
            const ids = card.dataset.promotionProducts.split(',').filter(Boolean);
            const visible = valid && (!ids.length || ids.some(id => id.toUpperCase() === productId.toUpperCase()));
            card.hidden = !visible;
            if (visible) count++;
        });
        section.hidden = count === 0;
    }

    function dimension(product, kind) {
        return ({
            condition: product.conditionValue,
            storage: product.storage,
            color: product.color,
            warranty: String(product.warrantyMonths)
        })[kind] ?? '';
    }

    function markSelectedOptions() {
        detail.querySelectorAll('[data-select-variant]').forEach(button => {
            const selected = button.dataset.variantValue === String(selection?.[button.dataset.variantKind] ?? '');
            button.classList.toggle('is-selected', selected);
            button.setAttribute('aria-pressed', String(selected));
        });
    }

    function updateOptionAvailability() {
        if (!selection) return;
        detail.querySelectorAll('[data-select-variant]').forEach(button => {
            const kind = button.dataset.variantKind;
            const value = button.dataset.variantValue;
            let matching = [];

            // Strict hierarchy: Condition -> Storage -> Color -> Warranty
            if (kind === 'condition') {
                matching = variants.filter(p => String(dimension(p, 'condition')) === String(value));
            } else if (kind === 'storage') {
                matching = variants.filter(p =>
                    String(dimension(p, 'condition')) === String(selection.condition) &&
                    String(dimension(p, 'storage')) === String(value));
            } else if (kind === 'color') {
                matching = variants.filter(p =>
                    String(dimension(p, 'condition')) === String(selection.condition) &&
                    String(dimension(p, 'storage')) === String(selection.storage) &&
                    String(dimension(p, 'color')) === String(value));
            } else if (kind === 'warranty') {
                matching = variants.filter(p =>
                    String(dimension(p, 'condition')) === String(selection.condition) &&
                    String(dimension(p, 'storage')) === String(selection.storage) &&
                    String(dimension(p, 'color')) === String(selection.color) &&
                    String(dimension(p, 'warranty')) === String(value));
            }

            const totalStock = matching.reduce((sum, p) => sum + Math.max(0, Number(p.stock) || 0), 0);
            const existsForScope = matching.length > 0;
            const available = existsForScope && totalStock > 0;
            const isSelected = String(selection[kind]) === String(value);

            button.disabled = !available;
            button.setAttribute('aria-disabled', String(!available));
            button.classList.toggle('is-out-of-stock', existsForScope && totalStock <= 0);
            button.classList.toggle('is-unavailable-option', !existsForScope);
            if (!available && !isSelected) {
                button.title = existsForScope ? 'Tạm hết hàng' : 'Không có cho phiên bản đang chọn';
            } else if (kind === 'color') {
                button.title = available ? `${value} (Còn ${totalStock} máy)` : `${value} (Hết hàng)`;
            }
        });
    }

    function selectedLabel(kind) {
        const button = Array.from(detail.querySelectorAll('[data-select-variant]'))
            .find(option => option.dataset.variantKind === kind && option.dataset.variantValue === selection?.[kind]);
        if (!button) return '';
        if (kind === 'condition') {
            const [type, grade] = selection.condition.split('|');
            const label = type === 'New' ? 'Máy mới' : type === 'Refurbished' ? 'Máy tân trang (CPO)' : 'Máy đã dùng';
            return label + (grade ? ' · ' + grade : '');
        }
        if (kind === 'storage') return button.textContent.trim();
        if (kind === 'color') return button.querySelector('small')?.textContent.trim() || selection.color;
        return button.textContent.trim();
    }

    function syncVariant(product) {
        activeProduct = product;
        selection = {
            condition: product.conditionValue,
            storage: product.storage,
            color: product.color,
            warranty: String(product.warrantyMonths)
        };
        detail.dataset.productId = product.productId;
        detail.dataset.pendingSelection = 'false';

        setText('[data-variant-name]', product.modelSeries);
        setText('[data-variant-description]', product.description);
        setText('[data-variant-full-name]', product.productName);
        setText('[data-variant-long-description]', product.description);
        setText('[data-variant-long-condition]', product.conditionDescription);
        setText('[data-variant-product-code]', product.productId);
        setText('[data-variant-caption-id]', product.productId);
        const barcodeHost = detail.querySelector('[data-variant-barcode]');
        if (barcodeHost && window.PhoneStoreBarcode) {
            barcodeHost.dataset.barcode = product.productId;
            barcodeHost.dataset.barcodePreview = product.productId;
            barcodeHost.dataset.barcodeTitle = product.productName || product.modelSeries;
            window.PhoneStoreBarcode.renderAll(barcodeHost.parentElement || detail);
        }
        setText('[data-variant-sku]', product.sku);
        setText('[data-variant-color]', product.color);
        setText('[data-current-color]', product.color);
        setText('[data-current-condition]', product.conditionText);
        setText('[data-current-storage]', product.storageLabel || product.storage);
        setText('[data-variant-warranty-label]', product.warrantyText);
        setText('[data-variant-condition-description]', product.conditionDescription);

        const image = detail.querySelector('[data-variant-image]');
        const fallback = detail.querySelector('.phone-gallery__fallback');
        if (image) {
            const nextImage = new URL(product.image || '', window.location.href).href;
            if (image.src !== nextImage) image.src = product.image || '';
            image.alt = product.productName || product.modelSeries;
            image.style.display = '';
        }
        if (fallback) fallback.hidden = true;

        setText('[data-variant-price]', formatPrice(product.price));
        detail.querySelector('[data-variant-price]')?.classList.remove('is-variant-unavailable');
        const original = detail.querySelector('[data-variant-original]');
        const savings = detail.querySelector('[data-variant-savings]');
        const hasDiscount = Number(product.originalPrice) > Number(product.price);
        if (original) {
            original.textContent = formatPrice(product.originalPrice);
            original.style.display = hasDiscount ? '' : 'none';
        }
        if (savings) {
            savings.textContent = hasDiscount ? 'Tiết kiệm ' + formatPrice(product.originalPrice - product.price) : '';
            savings.style.display = hasDiscount ? '' : 'none';
        }

        const stock = detail.querySelector('[data-variant-stock]');
        if (stock) {
            const qty = Math.max(0, Number(product.stock) || 0);
            const available = qty > 0;
            const lowStock = available && qty < 5;
            stock.classList.toggle('is-available', available && !lowStock);
            stock.classList.toggle('is-low', lowStock);
            stock.classList.toggle('is-unavailable', !available);
            stock.classList.remove('is-configuration-unavailable');
            const icon = document.createElement('i');
            icon.className = 'fa-solid ' + (!available ? 'fa-circle-xmark' : lowStock ? 'fa-triangle-exclamation' : 'fa-circle-check');
            icon.setAttribute('aria-hidden', 'true');
            const label = !available
                ? ' Tạm hết hàng'
                : lowStock
                    ? ` Sắp hết hàng · Còn ${qty} máy trong kho`
                    : ` Còn ${qty} máy trong kho`;
            stock.replaceChildren(icon, document.createTextNode(label));
        }

        const specs = {
            screen: [product.screen, product.resolution].filter(Boolean).join(' · '),
            chip: product.chipset,
            ram: product.ram,
            storage: product.storageLabel,
            camera: product.camera,
            battery: [product.battery, product.chargingTechnology].filter(Boolean).join(' · '),
            ports: product.ports,
            weight: product.weight ? product.weight + ' g' : '',
            condition: product.conditionText,
            warranty: product.warrantyText
        };
        Object.entries(specs).forEach(([key, value]) => {
            const node = detail.querySelector('[data-variant-spec="' + key + '"]');
            if (node) node.textContent = value || 'Đang cập nhật';
        });

        detail.querySelectorAll('[data-add-cart], [data-buy-now]').forEach(button => {
            button.dataset.productId = product.productId;
            button.dataset.name = product.productName;
            button.dataset.price = String(product.price);
            button.dataset.image = product.image || '';
            button.dataset.stock = String(product.stock);
            button.dataset.color = product.color || '';
            button.dataset.condition = product.conditionText || '';
            button.dataset.storage = product.storageLabel || '';
            button.dataset.warranty = product.warrantyText || '';
            button.disabled = Number(product.stock) < 1;
        });

        const reviewId = document.getElementById('review-product-id');
        if (reviewId) reviewId.value = product.productId;
        updateReviewEligibility(product.productId);
        updatePromotions(product.productId);
        const messageLink = detail.querySelector('[data-variant-message]');
        if (messageLink) {
            messageLink.href = product.supportUrl;
            messageLink.dataset.supportProduct = product.productId;
            messageLink.dataset.supportMessage = `Tôi muốn tư vấn ${product.productName}: ${product.conditionText}, ${product.storageLabel}, ${product.color}, bảo hành ${product.warrantyText}.`;
        }

        markSelectedOptions();
        updateOptionAvailability();

        if (product.detailsUrl) history.replaceState(null, '', product.detailsUrl);
    }

    function selectVariant(button) {
        if (!activeProduct || !selection || button.disabled) return;

        const kind = button.dataset.variantKind;
        const value = button.dataset.variantValue;
        const keys = ['condition', 'storage', 'color', 'warranty'];
        const nextSelection = { ...selection, [kind]: value };

        // 1. Exact 4-dimension match (in-stock preferred)
        const exactMatch = variants.find(p =>
            keys.every(k => String(dimension(p, k)) === String(nextSelection[k])) && Number(p.stock) > 0);
        if (exactMatch) {
            syncVariant(exactMatch);
            return;
        }

        // 2. Hierarchical cascade: never jump parent levels!
        //    condition -> keep storage/color if possible
        //    storage   -> lock condition, keep color if possible
        //    color     -> lock condition + storage
        //    warranty  -> lock condition + storage + color
        let scoped = [];
        if (kind === 'condition') {
            scoped = variants.filter(p => String(dimension(p, 'condition')) === String(value) && Number(p.stock) > 0);
        } else if (kind === 'storage') {
            scoped = variants.filter(p =>
                String(dimension(p, 'condition')) === String(selection.condition) &&
                String(dimension(p, 'storage')) === String(value) &&
                Number(p.stock) > 0);
        } else if (kind === 'color') {
            scoped = variants.filter(p =>
                String(dimension(p, 'condition')) === String(selection.condition) &&
                String(dimension(p, 'storage')) === String(selection.storage) &&
                String(dimension(p, 'color')) === String(value) &&
                Number(p.stock) > 0);
        } else if (kind === 'warranty') {
            scoped = variants.filter(p =>
                String(dimension(p, 'condition')) === String(selection.condition) &&
                String(dimension(p, 'storage')) === String(selection.storage) &&
                String(dimension(p, 'color')) === String(selection.color) &&
                String(dimension(p, 'warranty')) === String(value) &&
                Number(p.stock) > 0);
        }

        if (scoped.length > 0) {
            const best = scoped
                .map(p => {
                    let score = 0;
                    for (const k of keys) {
                        if (k !== kind && String(dimension(p, k)) === String(selection[k])) {
                            score += (k === 'warranty' ? 1 : 2);
                        }
                    }
                    return { product: p, score };
                })
                .sort((a, b) => b.score - a.score || Number(a.product.price) - Number(b.product.price))[0].product;
            syncVariant(best);
            return;
        }
    }

    document.addEventListener('click', event => {
        const option = event.target.closest('[data-select-variant]');
        if (!option || option.disabled) return;
        event.preventDefault();
        selectVariant(option);
    });

    // Apply initial hierarchical availability & stock state immediately on page load
    if (activeProduct) {
        syncVariant(activeProduct);
    }

    document.querySelectorAll('[data-add-cart], [data-buy-now]').forEach(button => {
        button.addEventListener('click', function () {
            const item = {
                productId: this.dataset.productId,
                name: this.dataset.name,
                price: Number(this.dataset.price),
                image: this.dataset.image,
                stock: Number(this.dataset.stock),
                color: this.dataset.color,
                condition: this.dataset.condition,
                storage: this.dataset.storage,
                warranty: this.dataset.warranty
            };

            if (!item.stock) {
                window.showToast?.('Sản phẩm hiện đã hết hàng.');
                return;
            }

            try { window.PhoneStoreCart.add(item); }
            catch (error) { window.showToast?.(error.message || 'Chưa thể lưu giỏ hàng. Vui lòng thử lại.'); return; }
            if (this.hasAttribute('data-buy-now')) {
                window.location.href = '/DienThoai/Cart';
                return;
            }

            window.showToast?.('Đã thêm ' + item.name + ' vào giỏ hàng.');
        });
    });
});
