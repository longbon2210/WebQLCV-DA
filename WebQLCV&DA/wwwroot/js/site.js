// ============================================================================
// TASKFLOW INTERACTIVE ENGINE (site.js)
// - Động cơ nghiêng 3D (Interactive 3D Tilt + ánh sáng phản xạ đồng cổ)
// - Cụm điêu khắc 3D xoay theo chuột (Parallax 3D) & bấm từng khối tương tác
// - PWA Service Worker + Modal "+ Ghi việc mới" (phím tắt Q) + Web Notification
// - Tự đóng mượt thông báo thành công + Đếm số mượt KPI
// ============================================================================
document.addEventListener('DOMContentLoaded', function () {
    const reduceMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    // 1. ĐỘNG CƠ TƯƠNG TÁC 3D CHO THẺ ([data-tilt3d])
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

        // 2. CỤM ĐIÊU KHẮC KIẾN TRÚC 3D XOAY THEO CHUỘT ([data-sculpture-stage])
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

    // Cho phép bấm trực tiếp vào từng khối điêu khắc 3D để xoay nảy vui mắt
    document.querySelectorAll('[data-sculpture-piece]').forEach(function (piece) {
        piece.addEventListener('click', function () {
            piece.classList.toggle('sculpture-piece-spun');
        });
    });

    // 3. Đăng ký PWA Service Worker
    if ('serviceWorker' in navigator) {
        navigator.serviceWorker.register('/sw.js').catch(function () { });
    }

    // 4. Bắt sự kiện cài đặt PWA lên điện thoại / máy tính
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

    // 5. Modal "+ Ghi việc mới" (Global Quick Capture)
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
            } catch { /* Giữ mặc định Hộp thư cá nhân */ }
        });
    }

    // Phím tắt 'Q' mở ngay Modal Ghi việc mới
    document.addEventListener('keydown', function (e) {
        if (e.key !== 'q' && e.key !== 'Q') return;
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        const tag = (document.activeElement?.tagName || '').toLowerCase();
        if (tag === 'input' || tag === 'textarea' || tag === 'select' || document.activeElement?.isContentEditable) return;
        if (!quickModalEl) return;

        e.preventDefault();
        bootstrap.Modal.getOrCreateInstance(quickModalEl).show();
    });

    // 6. Thông báo đẩy trên trình duyệt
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

    // 7. Tự đóng thông báo thành công sau 4.5s
    document.querySelectorAll('.alert-success.alert-dismissible').forEach(function (el) {
        setTimeout(function () {
            try { bootstrap.Alert.getOrCreateInstance(el).close(); } catch { }
        }, 4500);
    });

    // 8. Đếm số mượt KPI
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

    // 9. Trợ lý AI TaskFlow (Floating Chatbot)
    // shortcut: chat history lives in browser sessionStorage, add a ChatMessages table if cross-device sync is needed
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
