(() => {
    const reducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const finePointer = window.matchMedia && window.matchMedia('(pointer: fine)').matches;

    if (!reducedMotion && finePointer) {
        // 1. 60fps iOS 26 Liquid Glass specular light refraction following pointer
        const glassSelector = '.ps-perk-item, .cat-product-card, .product-card, .flash-card, .news-card, .promo-card, .p-card, .phone-gallery, .phone-buy-panel, .phone-related-card';
        let activeCard = null;
        let rafId = 0;
        let lastX = 0;
        let lastY = 0;

        document.addEventListener('pointermove', (event) => {
            const card = event.target instanceof Element ? event.target.closest(glassSelector) : null;
            if (!card) return;
            activeCard = card;
            lastX = event.clientX;
            lastY = event.clientY;
            if (rafId) return;
            rafId = requestAnimationFrame(() => {
                rafId = 0;
                if (!activeCard) return;
                const rect = activeCard.getBoundingClientRect();
                activeCard.style.setProperty('--mx', `${(lastX - rect.left).toFixed(1)}px`);
                activeCard.style.setProperty('--my', `${(lastY - rect.top).toFixed(1)}px`);
            });
        }, { passive: true });

        // 2. Subtle 3D optical tilt on Hero flagship stage
        const heroStage = document.querySelector('.ps-hero__stage');
        const phoneWrap = heroStage?.querySelector('.ps-phone-wrap');
        if (heroStage && phoneWrap) {
            let tiltRaf = 0;
            heroStage.addEventListener('pointermove', (e) => {
                if (tiltRaf) return;
                tiltRaf = requestAnimationFrame(() => {
                    tiltRaf = 0;
                    const rect = heroStage.getBoundingClientRect();
                    const nx = ((e.clientX - rect.left) / rect.width - 0.5) * 2;
                    const ny = ((e.clientY - rect.top) / rect.height - 0.5) * 2;
                    phoneWrap.style.transform = `perspective(950px) rotateY(${(nx * 3.8).toFixed(2)}deg) rotateX(${(-ny * 3.8).toFixed(2)}deg)`;
                });
            }, { passive: true });

            heroStage.addEventListener('pointerleave', () => {
                phoneWrap.style.transform = '';
            });
        }
    }

    // 3. Spring bounce animation whenever cart count badge updates
    const badges = document.querySelectorAll('[data-cart-badge], [data-cart-count], .ps-cart-badge, .cart-badge');
    if (badges.length && 'MutationObserver' in window) {
        badges.forEach((badge) => {
            const observer = new MutationObserver(() => {
                badge.classList.remove('is-bouncing');
                void badge.offsetWidth;
                badge.classList.add('is-bouncing');
            });
            observer.observe(badge, { childList: true, characterData: true, subtree: true });
        });
    }
})();
