document.addEventListener('DOMContentLoaded', function () {
    const reduceMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    if (!reduceMotion && window.matchMedia('(hover: hover)').matches) {
        document.querySelectorAll('[data-tilt3d]').forEach(function (card) {
            const maxTilt = parseFloat(card.dataset.tiltMax || '7');
            let rafId = 0;

            card.addEventListener('pointermove', function (e) {
                const rect = card.getBoundingClientRect();
                const px = (e.clientX - rect.left) / rect.width;
                const py = (e.clientY - rect.top) / rect.height;
                const rx = ((0.5 - py) * maxTilt * 2).toFixed(2);
                const ry = ((px - 0.5) * maxTilt * 2).toFixed(2);

                cancelAnimationFrame(rafId);
                rafId = requestAnimationFrame(function () {
                    card.style.setProperty('--mx', (px * 100).toFixed(1) + '%');
                    card.style.setProperty('--my', (py * 100).toFixed(1) + '%');
                    card.style.transform = `perspective(900px) rotateX(${rx}deg) rotateY(${ry}deg) translateY(-3px)`;
                });
            });

            card.addEventListener('pointerleave', function () {
                cancelAnimationFrame(rafId);
                card.style.transform = '';
            });
        });

        document.querySelectorAll('[data-sculpture-stage]').forEach(function (stage) {
            const scene = stage.querySelector('.sculpture-scene');
            if (!scene) return;
            let rafId = 0;

            stage.addEventListener('pointermove', function (e) {
                const rect = stage.getBoundingClientRect();
                const nx = ((e.clientX - rect.left) / rect.width - 0.5) * 2;
                const ny = ((e.clientY - rect.top) / rect.height - 0.5) * 2;
                cancelAnimationFrame(rafId);
                rafId = requestAnimationFrame(function () {
                    scene.style.transform = `rotateX(${(-ny * 12).toFixed(2)}deg) rotateY(${(nx * 16).toFixed(2)}deg)`;
                });
            });

            stage.addEventListener('pointerleave', function () {
                cancelAnimationFrame(rafId);
                scene.style.transform = 'rotateX(0deg) rotateY(0deg)';
            });
        });
    }

    document.querySelectorAll('[data-sculpture-piece]').forEach(function (piece) {
        piece.addEventListener('click', function () {
            piece.classList.toggle('sculpture-piece-spun');
        });
    });

    if ('serviceWorker' in navigator) {
        navigator.serviceWorker.register('/sw.js').catch(function () { });
    }

    let deferredInstallPrompt = null;
    const btnInstallPwa = document.getElementById('btnInstallPwa');

    window.addEventListener('beforeinstallprompt', function (e) {
        e.preventDefault();
        deferredInstallPrompt = e;
        btnInstallPwa?.classList.remove('d-none');
    });

    btnInstallPwa?.addEventListener('click', async function () {
        if (!deferredInstallPrompt) return;
        deferredInstallPrompt.prompt();
        await deferredInstallPrompt.userChoice.catch(function () { });
        deferredInstallPrompt = null;
        btnInstallPwa.classList.add('d-none');
    });

    const quickModalEl = document.getElementById('globalQuickCaptureModal');
    const quickProjectSelect = document.getElementById('qcProjectSelect');
    const quickReturnUrl = document.getElementById('qcReturnUrl');
    let quickTargetsLoaded = false;

    if (quickModalEl) {
        quickModalEl.addEventListener('show.bs.modal', async function () {
            if (quickReturnUrl) {
                quickReturnUrl.value = window.location.pathname + window.location.search;
            }
            setTimeout(() => document.getElementById('qcTitleInput')?.focus(), 180);

            if (quickTargetsLoaded || !quickProjectSelect) return;
            try {
                const res = await fetch('/Tasks/QuickCaptureTargets');
                if (!res.ok) return;
                const data = await res.json();
                quickTargetsLoaded = true;

                if (Array.isArray(data.projects)) {
                    data.projects.forEach(p => {
                        const opt = document.createElement('option');
                        opt.value = p.id;
                        opt.textContent = p.name;
                        quickProjectSelect.appendChild(opt);
                    });
                }
            } catch {  }
        });
    }

    document.addEventListener('keydown', function (e) {
        if (e.key !== 'q' && e.key !== 'Q') return;
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        const tag = (document.activeElement?.tagName || '').toLowerCase();
        if (tag === 'input' || tag === 'textarea' || tag === 'select' || document.activeElement?.isContentEditable) return;
        if (!quickModalEl) return;

        e.preventDefault();
        bootstrap.Modal.getOrCreateInstance(quickModalEl).show();
    });

    const btnEnableBrowserNotif = document.getElementById('btnEnableBrowserNotif');
    if ('Notification' in window && btnEnableBrowserNotif) {
        if (Notification.permission === 'default') {
            btnEnableBrowserNotif.classList.remove('d-none');
        }
        btnEnableBrowserNotif.addEventListener('click', async function (e) {
            e.stopPropagation();
            const perm = await Notification.requestPermission();
            if (perm === 'granted') {
                btnEnableBrowserNotif.classList.add('d-none');
                new Notification('TaskFlow đã bật nhắc việc!', {
                    body: 'Bạn sẽ nhận thông báo khi có công việc sắp đến hạn.',
                    icon: '/icons/icon.svg'
                });
            }
        });
    }

    const toastContainer = document.getElementById('tfToastContainer');
    const toastIcons = {
        success: 'bi-check-circle-fill',
        danger: 'bi-exclamation-octagon-fill',
        warning: 'bi-exclamation-triangle-fill',
        info: 'bi-info-circle-fill'
    };

    window.tfToast = function (message, type) {
        if (!message) return;
        const variant = toastIcons[type] ? type : 'success';
        if (!toastContainer) return;

        const toastEl = document.createElement('div');
        toastEl.className = `toast tf-toast tf-toast-${variant} border-0`;
        toastEl.setAttribute('role', variant === 'danger' ? 'alert' : 'status');
        toastEl.setAttribute('aria-live', variant === 'danger' ? 'assertive' : 'polite');
        toastEl.setAttribute('aria-atomic', 'true');

        const bodyWrap = document.createElement('div');
        bodyWrap.className = 'd-flex align-items-center gap-2 px-3 py-2';

        const iconEl = document.createElement('i');
        iconEl.className = `bi ${toastIcons[variant]} tf-toast-icon flex-shrink-0`;

        const textEl = document.createElement('div');
        textEl.className = 'toast-body p-0 flex-grow-1 small fw-medium';
        textEl.textContent = String(message);

        const closeBtn = document.createElement('button');
        closeBtn.type = 'button';
        closeBtn.className = 'btn-close btn-close-sm ms-1 flex-shrink-0';
        closeBtn.setAttribute('data-bs-dismiss', 'toast');
        closeBtn.setAttribute('aria-label', 'Đóng thông báo');

        bodyWrap.append(iconEl, textEl, closeBtn);
        toastEl.appendChild(bodyWrap);
        toastContainer.appendChild(toastEl);

        const delay = variant === 'danger' ? 5500 : 4000;
        const bsToast = bootstrap.Toast.getOrCreateInstance(toastEl, { delay, autohide: true });
        toastEl.addEventListener('hidden.bs.toast', function () {
            toastEl.remove();
        });
        bsToast.show();
    };

    const initialToastsEl = document.getElementById('tfInitialToasts');
    if (initialToastsEl) {
        try {
            const list = JSON.parse(initialToastsEl.textContent || '[]');
            if (Array.isArray(list)) {
                list.forEach(item => window.tfToast(item.message, item.type));
            }
        } catch { }
    }

    document.querySelectorAll('.alert-success.alert-dismissible').forEach(function (el) {
        setTimeout(function () {
            try { bootstrap.Alert.getOrCreateInstance(el).close(); } catch { }
        }, 4500);
    });

    const confirmModalEl = document.getElementById('tfConfirmModal');
    const confirmTitleEl = document.getElementById('tfConfirmTitle');
    const confirmMsgEl = document.getElementById('tfConfirmMessage');
    const confirmOkBtn = document.getElementById('tfConfirmOkBtn');
    const confirmIconWrap = document.getElementById('tfConfirmIconWrap');
    const confirmIconEl = document.getElementById('tfConfirmIcon');
    let pendingConfirmForm = null;

    if (confirmModalEl && confirmOkBtn) {
        const bsConfirmModal = bootstrap.Modal.getOrCreateInstance(confirmModalEl);

        document.addEventListener('submit', function (e) {
            const form = e.target;
            if (!(form instanceof HTMLFormElement)) return;
            const confirmMsg = form.getAttribute('data-confirm');
            if (!confirmMsg) return;

            if (form.dataset.tfConfirmed === '1') {
                delete form.dataset.tfConfirmed;
                return;
            }

            e.preventDefault();
            pendingConfirmForm = form;

            const variant = form.getAttribute('data-confirm-variant') || 'danger';
            const title = form.getAttribute('data-confirm-title') || 'Xác nhận thao tác';
            const btnLabel = form.getAttribute('data-confirm-btn') || (variant === 'danger' ? 'Xóa' : 'Xác nhận');

            if (confirmTitleEl) confirmTitleEl.textContent = title;
            if (confirmMsgEl) confirmMsgEl.textContent = confirmMsg;
            confirmOkBtn.textContent = btnLabel;
            confirmOkBtn.className = `btn btn-${variant} btn-sm px-3`;

            if (confirmIconWrap && confirmIconEl) {
                const isDanger = variant === 'danger';
                confirmIconWrap.className = `tf-confirm-icon ${isDanger ? 'tf-confirm-icon-danger' : 'tf-confirm-icon-primary'} mx-auto mb-3`;
                confirmIconEl.className = isDanger ? 'bi bi-exclamation-triangle-fill' : 'bi bi-question-circle-fill';
            }

            bsConfirmModal.show();
        });

        confirmOkBtn.addEventListener('click', function () {
            if (!pendingConfirmForm) return;
            const formToSubmit = pendingConfirmForm;
            pendingConfirmForm = null;
            formToSubmit.dataset.tfConfirmed = '1';
            bsConfirmModal.hide();
            if (typeof formToSubmit.requestSubmit === 'function') {
                formToSubmit.requestSubmit();
            } else {
                formToSubmit.submit();
            }
        });

        confirmModalEl.addEventListener('hidden.bs.modal', function () {
            pendingConfirmForm = null;
        });
    }

    if (!reduceMotion) {
        document.querySelectorAll('[data-countup]').forEach(function (el) {
            const target = parseInt(el.dataset.countup || '0', 10);
            if (!target || target <= 0) return;
            const duration = 420;
            const startTime = performance.now();
            function tick(now) {
                const progress = Math.min(1, (now - startTime) / duration);
                const eased = 1 - Math.pow(1 - progress, 3);
                el.textContent = String(Math.round(target * eased));
                if (progress < 1) requestAnimationFrame(tick);
            }
            el.textContent = '0';
            requestAnimationFrame(tick);
        });
    }

    const chatFab = document.getElementById('tfChatFab');
    const chatPanel = document.getElementById('tfChatPanel');
    const chatClose = document.getElementById('tfChatClose');
    const chatClear = document.getElementById('tfChatClear');
    const chatForm = document.getElementById('tfChatForm');
    const chatInput = document.getElementById('tfChatInput');
    const chatSend = document.getElementById('tfChatSend');
    const chatMessages = document.getElementById('tfChatMessages');

    if (chatFab && chatPanel && chatForm && chatInput && chatMessages) {
        const STORAGE_KEY = 'tf_ai_chat_history_v1';
        let chatHistory = [];
        try {
            const saved = JSON.parse(sessionStorage.getItem(STORAGE_KEY) || '[]');
            if (Array.isArray(saved)) chatHistory = saved.slice(-12);
        } catch { chatHistory = []; }

        function formatSafeReply(text) {
            const escaped = String(text || '')
                .replace(/&/g, '&amp;')
                .replace(/</g, '&lt;')
                .replace(/>/g, '&gt;');
            return escaped
                .replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>')
                .replace(/`([^`]+)`/g, '<code>$1</code>')
                .replace(/\n/g, '<br />');
        }

        function appendBubble(role, text) {
            const div = document.createElement('div');
            div.className = 'tf-chat-bubble ' + (role === 'user' ? 'tf-chat-bubble-user' : 'tf-chat-bubble-ai');
            if (role === 'user') div.textContent = text;
            else div.innerHTML = formatSafeReply(text);
            chatMessages.appendChild(div);
            chatMessages.scrollTop = chatMessages.scrollHeight;
            return div;
        }

        chatHistory.forEach(t => appendBubble(t.role === 'model' ? 'model' : 'user', t.text));

        function toggleChat(forceOpen) {
            const shouldOpen = typeof forceOpen === 'boolean' ? forceOpen : chatPanel.classList.contains('d-none');
            chatPanel.classList.toggle('d-none', !shouldOpen);
            chatFab.setAttribute('aria-expanded', shouldOpen ? 'true' : 'false');
            if (shouldOpen) {
                chatMessages.scrollTop = chatMessages.scrollHeight;
                setTimeout(() => chatInput.focus(), 60);
            }
        }

        chatFab.addEventListener('click', () => toggleChat());
        chatClose?.addEventListener('click', () => toggleChat(false));
        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && !chatPanel.classList.contains('d-none')) toggleChat(false);
        });

        chatClear?.addEventListener('click', () => {
            chatHistory = [];
            try { sessionStorage.removeItem(STORAGE_KEY); } catch { }
            chatMessages.querySelectorAll('.tf-chat-bubble').forEach(el => el.remove());
        });

        async function sendChatPrompt(text) {
            const message = (text || '').trim();
            if (!message || chatSend.disabled) return;

            appendBubble('user', message);
            chatInput.value = '';
            chatSend.disabled = true;
            const thinkingBubble = appendBubble('model', 'Đang suy nghĩ...');

            try {
                const token = document.querySelector('#layout-af-token input[name="__RequestVerificationToken"]')?.value || '';
                const res = await fetch('/Chat/Ask', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': token
                    },
                    body: JSON.stringify({ message, history: chatHistory.slice(-6) })
                });

                const data = await res.json().catch(() => ({}));
                const reply = res.ok
                    ? (data.reply || 'Mình chưa nhận được phản hồi từ AI.')
                    : (data.error || 'Không gửi được câu hỏi. Vui lòng thử lại.');

                thinkingBubble.innerHTML = formatSafeReply(reply);
                if (res.ok && data.actionUrl && typeof data.actionUrl === 'string' && data.actionUrl.startsWith('/')) {
                    const linkWrap = document.createElement('div');
                    linkWrap.className = 'mt-2';
                    const link = document.createElement('a');
                    link.href = data.actionUrl;
                    link.className = 'btn btn-sm btn-primary py-1 px-3';
                    link.textContent = (data.actionLabel || 'Mở ngay') + ' →';
                    linkWrap.appendChild(link);
                    thinkingBubble.appendChild(linkWrap);
                }
                chatMessages.scrollTop = chatMessages.scrollHeight;

                if (res.ok && data.reply) {
                    chatHistory.push({ role: 'user', text: message }, { role: 'model', text: data.reply });
                    chatHistory = chatHistory.slice(-12);
                    try { sessionStorage.setItem(STORAGE_KEY, JSON.stringify(chatHistory)); } catch { }
                }
            } catch {
                thinkingBubble.textContent = 'Mất kết nối tới máy chủ. Vui lòng thử lại.';
            } finally {
                chatSend.disabled = false;
                chatInput.focus();
            }
        }

        chatForm.addEventListener('submit', (e) => {
            e.preventDefault();
            sendChatPrompt(chatInput.value);
        });

        chatMessages.querySelectorAll('.tf-chat-chip').forEach(btn => {
            btn.addEventListener('click', () => sendChatPrompt(btn.dataset.prompt || btn.textContent));
        });
    }
});
