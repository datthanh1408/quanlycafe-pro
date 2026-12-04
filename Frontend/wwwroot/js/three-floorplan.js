/* ==========================================================================
   THREE.JS MODULE 3: KHÔNG GIAN SƠ ĐỒ BÀN 3D THỰC TẾ & ĐIỀU PHỐI THỜI GIAN THỰC
   Dùng tại: /reservation, /staff/tables, /staff/pos, /admin/tables, /checkout
   ========================================================================== */
import * as THREE from '../lib/three/three.module.min.js';
import { OrbitControls } from '../lib/three/OrbitControls.js';

export function initFloorPlan3D(options) {
    const {
        containerId,
        tooltipId,
        tables = [],
        editable = false,
        onlySelectAvailable = false,
        initialSelectedId = null,
        onSelectTable = () => {},
        onPositionChanged = () => {}
    } = options;

    const container = document.getElementById(containerId);
    const tooltip = tooltipId ? document.getElementById(tooltipId) : null;
    if (!container) return null;

    let scene, camera, renderer, controls;
    try {
        const probeCanvas = document.createElement('canvas');
        const hasGl = !!(window.WebGLRenderingContext &&
            (probeCanvas.getContext('webgl2') || probeCanvas.getContext('webgl') || probeCanvas.getContext('experimental-webgl')));
        if (!hasGl) throw new Error('WebGL unavailable');

        scene = new THREE.Scene();
        scene.background = new THREE.Color(0x16120f);
        scene.fog = new THREE.FogExp2(0x16120f, 0.015);

        const width = container.clientWidth || 640;
        const height = container.clientHeight || 360;
        camera = new THREE.PerspectiveCamera(40, width / height, 0.1, 100);
        camera.position.set(0, 14.2, 14.0);

        renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
        renderer.setSize(width, height);
        renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
        renderer.shadowMap.enabled = true;
        renderer.shadowMap.type = THREE.PCFSoftShadowMap;
        container.appendChild(renderer.domElement);

        controls = new OrbitControls(camera, renderer.domElement);
        controls.enableDamping = true;
        controls.dampingFactor = 0.08;
        controls.maxPolarAngle = Math.PI / 2.15;
        controls.minDistance = 4.5;
        controls.maxDistance = 28;
        controls.target.set(0, 0, 1.0);
    } catch (_) {
        if (!container.querySelector('.webgl-fallback-notice') && !container.querySelector('.webgl-fallback-box')) {
            const notice = document.createElement('div');
            notice.className = 'webgl-fallback-notice d-flex flex-column align-items-center justify-content-center h-100 p-4 text-center text-white';
            notice.style.minHeight = '240px';
            notice.innerHTML = '<i class="bi bi-grid-3x3-gap-fill fs-2 text-warning mb-2"></i><div class="fw-semibold mb-1">Thiết bị không bật tăng tốc 3D (WebGL)</div><div class="small text-white-50">Bạn vẫn có thể xem trạng thái và chọn bàn đầy đủ ở chế độ Sơ đồ 2D hoặc danh sách chọn bàn.</div>';
            container.appendChild(notice);
        }
        return null;
    }

    // 1. Hệ thống ánh sáng Cafe ấm cúng (Warm Specialty Coffee Ambiance)
    scene.add(new THREE.AmbientLight(0xfff4e6, 0.85));

    const sunLight = new THREE.DirectionalLight(0xfff8ed, 1.35);
    sunLight.position.set(8, 18, 12);
    sunLight.castShadow = true;
    sunLight.shadow.mapSize.width = 1024;
    sunLight.shadow.mapSize.height = 1024;
    scene.add(sunLight);

    const warmBarLight = new THREE.PointLight(0xffb347, 1.2, 12);
    warmBarLight.position.set(-4.2, 3.2, -4.5);
    scene.add(warmBarLight);

    const warmLoungeLight = new THREE.PointLight(0xffcc80, 0.9, 11);
    warmLoungeLight.position.set(4.3, 3.2, -2.2);
    scene.add(warmLoungeLight);

    // 2. Tạo texture sàn gỗ & sân vườn thực tế bằng Canvas
    function createWoodPlankTexture(baseHex, lineHex) {
        const cnv = document.createElement('canvas');
        cnv.width = 256;
        cnv.height = 256;
        const ctx = cnv.getContext('2d');
        ctx.fillStyle = baseHex;
        ctx.fillRect(0, 0, 256, 256);
        ctx.strokeStyle = lineHex;
        ctx.lineWidth = 2;
        for (let y = 0; y < 256; y += 32) {
            ctx.beginPath();
            ctx.moveTo(0, y);
            ctx.lineTo(256, y);
            ctx.stroke();
            const offset = (y / 32) % 2 === 0 ? 64 : 160;
            ctx.beginPath();
            ctx.moveTo(offset, y);
            ctx.lineTo(offset, y + 32);
            ctx.stroke();
        }
        const tex = new THREE.CanvasTexture(cnv);
        tex.wrapS = THREE.RepeatWrapping;
        tex.wrapT = THREE.RepeatWrapping;
        tex.repeat.set(4, 6);
        return tex;
    }

    function createGardenTexture() {
        const cnv = document.createElement('canvas');
        cnv.width = 256;
        cnv.height = 256;
        const ctx = cnv.getContext('2d');
        ctx.fillStyle = '#28422b';
        ctx.fillRect(0, 0, 256, 256);
        // Đá lát sân vườn
        ctx.fillStyle = '#3e5641';
        for (let r = 0; r < 4; r++) {
            for (let c = 0; c < 4; c++) {
                ctx.beginPath();
                ctx.roundRect(c * 64 + 6, r * 64 + 6, 52, 52, 8);
                ctx.fill();
            }
        }
        const tex = new THREE.CanvasTexture(cnv);
        tex.wrapS = THREE.RepeatWrapping;
        tex.wrapT = THREE.RepeatWrapping;
        tex.repeat.set(3, 3);
        return tex;
    }

    const texTang1 = createWoodPlankTexture('#5c3d28', '#3e2718');
    const texTang2 = createWoodPlankTexture('#6e4b32', '#4a301e');
    const texGarden = createGardenTexture();

    // 3. Dựng 3 Phân Khu Kiến Trúc Thực Tế
    function createZoneSlab(w, d, x, z, texture, borderHex, labelText, subLabel) {
        const slab = new THREE.Mesh(
            new THREE.BoxGeometry(w, 0.26, d),
            new THREE.MeshStandardMaterial({ map: texture, roughness: 0.75 })
        );
        slab.position.set(x, -0.13, z);
        slab.receiveShadow = true;
        scene.add(slab);

        // Viền bo sàn
        const frame = new THREE.Mesh(
            new THREE.BoxGeometry(w + 0.12, 0.28, d + 0.12),
            new THREE.MeshStandardMaterial({ color: borderHex, roughness: 0.6 })
        );
        frame.position.set(x, -0.15, z);
        scene.add(frame);

        // Nhãn khu vực rõ nét trên mặt sàn
        const cnv = document.createElement('canvas');
        cnv.width = 512;
        cnv.height = 128;
        const ctx = cnv.getContext('2d');
        ctx.fillStyle = 'rgba(20, 14, 10, 0.55)';
        ctx.beginPath();
        ctx.roundRect(16, 14, 480, 100, 18);
        ctx.fill();
        ctx.fillStyle = 'rgba(255, 243, 224, 0.88)';
        ctx.font = 'bold 38px "Segoe UI", sans-serif';
        ctx.textAlign = 'center';
        ctx.fillText(labelText.toUpperCase(), 256, 62);
        ctx.fillStyle = 'rgba(230, 190, 140, 0.85)';
        ctx.font = '22px "Segoe UI", sans-serif';
        ctx.fillText(subLabel, 256, 96);

        const tex = new THREE.CanvasTexture(cnv);
        const labelPlane = new THREE.Mesh(
            new THREE.PlaneGeometry(4.4, 1.1),
            new THREE.MeshBasicMaterial({ map: tex, transparent: true, depthWrite: false })
        );
        labelPlane.rotation.x = -Math.PI / 2;
        labelPlane.position.set(x, 0.015, z + d / 2 - 0.72);
        scene.add(labelPlane);
    }

    createZoneSlab(8.2, 13.5, -4.2, 1.2, texTang1, 0x3b2416, 'Tầng 1', 'Sảnh Chính & Quầy Bar Espresso');
    createZoneSlab(8.2, 6.6, 4.3, -2.2, texTang2, 0x4b311f, 'Tầng 2', 'Không Gian Học Tập & Làm Việc');
    createZoneSlab(8.2, 6.5, 4.3, 4.7, texGarden, 0x223824, 'Sân vườn', 'Không Gian Xanh Ngoài Trời');

    // 4. Dựng Quầy Bar Pha Chế Espresso, Tủ Bánh Ngọt & Cây Cảnh
    function buildCafeArchitecture() {
        const archGroup = new THREE.Group();

        // Tường hậu Quầy Bar Tầng 1
        const backWall = new THREE.Mesh(
            new THREE.BoxGeometry(8.2, 2.2, 0.22),
            new THREE.MeshStandardMaterial({ color: 0x362214, roughness: 0.7 })
        );
        backWall.position.set(-4.2, 1.1, -5.45);
        archGroup.add(backWall);

        // Thân Quầy Bar Gỗ Lam
        const barCounter = new THREE.Mesh(
            new THREE.BoxGeometry(5.8, 1.02, 1.15),
            new THREE.MeshStandardMaterial({ color: 0x4a2c18, roughness: 0.5 })
        );
        barCounter.position.set(-4.2, 0.51, -4.6);
        barCounter.castShadow = true;
        archGroup.add(barCounter);

        // Mặt đá Marble trắng trên quầy Bar
        const barTop = new THREE.Mesh(
            new THREE.BoxGeometry(6.0, 0.08, 1.28),
            new THREE.MeshStandardMaterial({ color: 0xf5efe6, roughness: 0.2 })
        );
        barTop.position.set(-4.2, 1.05, -4.6);
        archGroup.add(barTop);

        // Máy pha Espresso chuyên nghiệp 2 group
        const espressoMachine = new THREE.Mesh(
            new THREE.BoxGeometry(1.1, 0.48, 0.55),
            new THREE.MeshStandardMaterial({ color: 0xb91c1c, metalness: 0.5, roughness: 0.3 })
        );
        espressoMachine.position.set(-5.4, 1.33, -4.6);
        archGroup.add(espressoMachine);

        const espressoTop = new THREE.Mesh(
            new THREE.BoxGeometry(1.14, 0.06, 0.58),
            new THREE.MeshStandardMaterial({ color: 0xd1d5db, metalness: 0.8, roughness: 0.2 })
        );
        espressoTop.position.set(-5.4, 1.59, -4.6);
        archGroup.add(espressoTop);

        // Tủ kính trưng bày bánh ngọt (Pastry Showcase)
        const pastryCase = new THREE.Mesh(
            new THREE.BoxGeometry(1.5, 0.62, 0.75),
            new THREE.MeshStandardMaterial({ color: 0xdbeafe, transparent: true, opacity: 0.55, roughness: 0.1 })
        );
        pastryCase.position.set(-2.6, 1.4, -4.6);
        archGroup.add(pastryCase);

        // Máy POS thu ngân tại quầy
        const posScreen = new THREE.Mesh(
            new THREE.BoxGeometry(0.42, 0.34, 0.12),
            new THREE.MeshStandardMaterial({ color: 0x1f2937 })
        );
        posScreen.position.set(-4.0, 1.26, -4.35);
        posScreen.rotation.x = -0.25;
        archGroup.add(posScreen);

        // Bảng hiệu ĐẠT MỘC COFFEE phát sáng ấm trên tường Bar
        const signCnv = document.createElement('canvas');
        signCnv.width = 512;
        signCnv.height = 96;
        const sctx = signCnv.getContext('2d');
        sctx.fillStyle = '#24150b';
        sctx.fillRect(0, 0, 512, 96);
        sctx.strokeStyle = '#c8782a';
        sctx.lineWidth = 4;
        sctx.strokeRect(6, 6, 500, 84);
        sctx.fillStyle = '#ffedd5';
        sctx.font = 'bold 34px "Segoe UI", sans-serif';
        sctx.textAlign = 'center';
        sctx.fillText('☕ ĐẠT MỘC COFFEE - QUẦY BAR', 256, 60);
        const signTex = new THREE.CanvasTexture(signCnv);
        const signBoard = new THREE.Mesh(
            new THREE.PlaneGeometry(4.8, 0.85),
            new THREE.MeshBasicMaterial({ map: signTex })
        );
        signBoard.position.set(-4.2, 1.65, -5.32);
        archGroup.add(signBoard);

        // Vách kính ngăn Tầng 2 và Sân vườn
        const glassDivider = new THREE.Mesh(
            new THREE.BoxGeometry(8.0, 1.1, 0.08),
            new THREE.MeshStandardMaterial({ color: 0x93c5fd, transparent: true, opacity: 0.28 })
        );
        glassDivider.position.set(4.3, 0.55, 1.25);
        archGroup.add(glassDivider);

        // Cây xanh trang trí quanh Sân vườn & góc quán
        function addTree(tx, tz, scale = 1.0) {
            const tree = new THREE.Group();
            const pot = new THREE.Mesh(
                new THREE.CylinderGeometry(0.28 * scale, 0.22 * scale, 0.42 * scale, 12),
                new THREE.MeshStandardMaterial({ color: 0x9a5b32, roughness: 0.8 })
            );
            pot.position.y = 0.21 * scale;
            tree.add(pot);

            const trunk = new THREE.Mesh(
                new THREE.CylinderGeometry(0.06 * scale, 0.09 * scale, 0.7 * scale, 8),
                new THREE.MeshStandardMaterial({ color: 0x4a2f1d })
            );
            trunk.position.y = 0.65 * scale;
            tree.add(trunk);

            const foliageMat = new THREE.MeshStandardMaterial({ color: 0x15803d, roughness: 0.65 });
            const crown1 = new THREE.Mesh(new THREE.SphereGeometry(0.48 * scale, 12, 10), foliageMat);
            crown1.position.y = 1.15 * scale;
            tree.add(crown1);

            const crown2 = new THREE.Mesh(new THREE.SphereGeometry(0.36 * scale, 10, 8), foliageMat);
            crown2.position.set(0.18 * scale, 1.42 * scale, 0.1 * scale);
            tree.add(crown2);

            tree.position.set(tx, 0, tz);
            archGroup.add(tree);
        }

        addTree(0.7, 1.8, 0.95);
        addTree(7.9, 1.8, 1.05);
        addTree(0.7, 7.4, 1.0);
        addTree(7.9, 7.4, 1.1);
        addTree(-7.8, -4.8, 0.85);
        addTree(-0.6, -4.8, 0.85);

        scene.add(archGroup);
    }

    buildCafeArchitecture();

    const gridHelper = new THREE.GridHelper(20, 20, 0x6f4e37, 0x332922);
    gridHelper.position.set(0, 0.005, 1.2);
    gridHelper.visible = editable;
    scene.add(gridHelper);

    // Màu chuẩn: Trống (#10B981), Đang sử dụng (#F59E0B), Đã đặt trước (#3B82F6)
    const STATUS_COLORS = {
        0: 0x10b981,
        1: 0xf59e0b,
        2: 0x3b82f6
    };

    const STATUS_CSS = {
        0: '#10B981',
        1: '#F59E0B',
        2: '#3B82F6'
    };

    const STATUS_SHORT = {
        0: 'TRỐNG',
        1: 'CÓ KHÁCH',
        2: 'ĐÃ ĐẶT'
    };

    let currentTables = Array.isArray(tables) ? [...tables] : [];
    let selectedTableId = initialSelectedId;
    let dragModeEnabled = false;
    const tableGroups = new Map();
    const pickableHitboxes = [];

    function makeBadgeSprite(t, isSelected) {
        const cnv = document.createElement('canvas');
        cnv.width = 300;
        cnv.height = 148;
        const ctx = cnv.getContext('2d');

        const statusColor = isSelected ? '#FBBF24' : (STATUS_CSS[t.status] || '#10B981');

        ctx.fillStyle = isSelected ? 'rgba(45, 29, 14, 0.96)' : 'rgba(20, 15, 11, 0.90)';
        ctx.beginPath();
        ctx.roundRect(8, 8, 284, 132, 22);
        ctx.fill();

        ctx.lineWidth = isSelected ? 7 : 5;
        ctx.strokeStyle = statusColor;
        ctx.stroke();

        // Dòng 1: Mã bàn + Trạng thái
        ctx.fillStyle = '#FFFFFF';
        ctx.font = 'bold 34px "Segoe UI", sans-serif';
        ctx.textAlign = 'center';
        ctx.fillText(`${t.code} • ${STATUS_SHORT[t.status] || 'TRỐNG'}`, 150, 48);

        // Dòng 2: Sức chứa
        ctx.fillStyle = '#E5D3B3';
        ctx.font = '23px "Segoe UI", sans-serif';
        ctx.fillText(`Bàn ${t.capacity} ghế • ${t.zone}`, 150, 82);

        // Dòng 3: Chi tiết thực tế (Mã đơn đang mở hoặc Khung giờ khách đặt)
        let subLine = 'Sẵn sàng đón khách';
        if (t.activeOrderCode) {
            subLine = `Đơn: ${t.activeOrderCode}`;
        } else if (t.upcomingReservationInfo) {
            subLine = t.upcomingReservationInfo.length > 26
                ? t.upcomingReservationInfo.substring(0, 26) + '…'
                : t.upcomingReservationInfo;
        } else if (t.status === 1) {
            subLine = 'Đang phục vụ tại bàn';
        } else if (t.status === 2) {
            subLine = 'Đã giữ chỗ đặt trước';
        }

        ctx.fillStyle = statusColor;
        ctx.font = 'bold 21px "Segoe UI", sans-serif';
        ctx.fillText(subLine, 150, 116);

        const tex = new THREE.CanvasTexture(cnv);
        const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: tex, transparent: true }));
        sprite.scale.set(1.85, 0.91, 1);
        sprite.position.set(0, 1.68, 0);
        return sprite;
    }

    // Dựng chiếc ghế cafe 3D thực tế (có 4 chân, mặt đệm ngồi, tựa lưng cong)
    function createRealisticChair(woodMat, cushionMat) {
        const chair = new THREE.Group();

        // Mặt ghế ngồi
        const seat = new THREE.Mesh(new THREE.BoxGeometry(0.38, 0.06, 0.38), cushionMat);
        seat.position.y = 0.44;
        seat.castShadow = true;
        chair.add(seat);

        // Tựa lưng ghế (ở phía ngoài xa bàn)
        const backrest = new THREE.Mesh(new THREE.BoxGeometry(0.38, 0.40, 0.05), woodMat);
        backrest.position.set(0, 0.66, 0.17);
        backrest.rotation.x = 0.08;
        backrest.castShadow = true;
        chair.add(backrest);

        // 4 chân ghế
        const legGeo = new THREE.CylinderGeometry(0.025, 0.02, 0.44, 8);
        const offsets = [
            [-0.15, -0.15],
            [0.15, -0.15],
            [-0.15, 0.15],
            [0.15, 0.15]
        ];
        offsets.forEach(([lx, lz]) => {
            const leg = new THREE.Mesh(legGeo, woodMat);
            leg.position.set(lx, 0.22, lz);
            chair.add(leg);
        });

        return chair;
    }

    function buildTablesScene() {
        tableGroups.forEach(g => scene.remove(g));
        tableGroups.clear();
        pickableHitboxes.length = 0;

        const darkIronMat = new THREE.MeshStandardMaterial({ color: 0x221f1d, metalness: 0.6, roughness: 0.4 });
        const woodChairMat = new THREE.MeshStandardMaterial({ color: 0x4a2e1b, roughness: 0.55 });
        const cushionMat = new THREE.MeshStandardMaterial({ color: 0xd6c5b3, roughness: 0.7 });

        currentTables.forEach(t => {
            const group = new THREE.Group();
            group.position.set(t.posX || 0, 0, t.posY || 0);
            group.userData = { table: t };

            const radius = t.capacity >= 6 ? 0.92 : (t.capacity <= 2 ? 0.58 : 0.74);
            const statusHex = STATUS_COLORS[t.status] ?? 0x10b981;
            const isSelected = selectedTableId === t.id;

            // Mặt bàn gỗ sồi ấm áp
            const topMat = new THREE.MeshStandardMaterial({
                color: isSelected ? 0xffe8b3 : 0xd9a066,
                roughness: 0.35
            });
            const top = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, 0.07, 32), topMat);
            top.position.y = 0.76;
            top.castShadow = true;
            top.receiveShadow = true;
            group.add(top);

            // Viền LED trạng thái quanh mặt bàn
            const rim = new THREE.Mesh(
                new THREE.TorusGeometry(radius + 0.02, 0.035, 12, 36),
                new THREE.MeshBasicMaterial({ color: isSelected ? 0xfbbf24 : statusHex })
            );
            rim.rotation.x = Math.PI / 2;
            rim.position.y = 0.76;
            group.add(rim);

            // Trụ chân bàn sắt sơn tĩnh điện + Đế tròn
            const pillar = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.09, 0.74, 16), darkIronMat);
            pillar.position.y = 0.37;
            group.add(pillar);

            const basePlate = new THREE.Mesh(new THREE.CylinderGeometry(radius * 0.48, radius * 0.52, 0.04, 24), darkIronMat);
            basePlate.position.y = 0.02;
            group.add(basePlate);

            // Vòng sáng Halo trạng thái dưới sàn
            const floorHalo = new THREE.Mesh(
                new THREE.RingGeometry(radius * 0.9, radius * (isSelected ? 1.32 : 1.12), 36),
                new THREE.MeshBasicMaterial({
                    color: isSelected ? 0xfbbf24 : statusHex,
                    side: THREE.DoubleSide,
                    transparent: true,
                    opacity: isSelected ? 0.95 : 0.65
                })
            );
            floorHalo.rotation.x = -Math.PI / 2;
            floorHalo.position.y = 0.025;
            group.add(floorHalo);

            // Xếp ghế có tựa lưng quay vào tâm bàn theo đúng sức chứa
            const seats = Math.min(Math.max(t.capacity || 4, 2), 8);
            for (let i = 0; i < seats; i++) {
                const angle = (i / seats) * Math.PI * 2;
                const chair = createRealisticChair(woodChairMat, cushionMat);
                const dist = radius + 0.34;
                chair.position.set(Math.cos(angle) * dist, 0, Math.sin(angle) * dist);
                chair.LookAtTarget = new THREE.Vector3(0, 0, 0);
                chair.rotation.y = -angle + Math.PI / 2;
                group.add(chair);
            }

            // Vật dụng thực tế trên mặt bàn theo trạng thái
            if (t.status === 0) {
                // Bàn trống: Kệ gỗ mã QR gọi món tại bàn nhỏ xinh ở giữa
                const qrStand = new THREE.Mesh(
                    new THREE.BoxGeometry(0.14, 0.18, 0.04),
                    new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.3 })
                );
                qrStand.position.set(0, 0.88, 0);
                group.add(qrStand);
            } else if (t.status === 1) {
                // Bàn đang có khách: Tách sứ cà phê + đĩa lót + ly trà đào
                const saucer = new THREE.Mesh(
                    new THREE.CylinderGeometry(0.14, 0.12, 0.02, 16),
                    new THREE.MeshStandardMaterial({ color: 0xffffff })
                );
                saucer.position.set(-0.18, 0.805, 0.1);
                group.add(saucer);

                const cup1 = new THREE.Mesh(
                    new THREE.CylinderGeometry(0.09, 0.07, 0.16, 16),
                    new THREE.MeshStandardMaterial({ color: 0x6f4e37 })
                );
                cup1.position.set(-0.18, 0.89, 0.1);
                group.add(cup1);

                const icedGlass = new THREE.Mesh(
                    new THREE.CylinderGeometry(0.095, 0.075, 0.24, 16),
                    new THREE.MeshStandardMaterial({ color: 0xf59e0b, transparent: true, opacity: 0.85 })
                );
                icedGlass.position.set(0.18, 0.92, -0.1);
                group.add(icedGlass);
            } else if (t.status === 2) {
                // Bàn đã đặt trước: Biển RESERVED chữ A màu xanh dương nổi bật
                const tentCard = new THREE.Mesh(
                    new THREE.ConeGeometry(0.18, 0.26, 4),
                    new THREE.MeshStandardMaterial({ color: 0x2563eb, roughness: 0.3 })
                );
                tentCard.position.set(0, 0.92, 0);
                tentCard.rotation.y = Math.PI / 4;
                group.add(tentCard);
            }

            // Nhãn thông tin bàn 3 dòng rõ nét
            group.add(makeBadgeSprite(t, isSelected));

            // Hitbox cảm ứng nhạy cho cả chuột và màn hình chạm POS
            const hitbox = new THREE.Mesh(
                new THREE.CylinderGeometry(radius + 0.45, radius + 0.45, 1.8, 16),
                new THREE.MeshBasicMaterial({ visible: false })
            );
            hitbox.position.y = 0.9;
            hitbox.userData = { tableId: t.id };
            group.add(hitbox);
            pickableHitboxes.push(hitbox);

            scene.add(group);
            tableGroups.set(t.id, group);
        });
    }

    buildTablesScene();

    // Raycasting cho Hover, Click & Kéo-Thả Admin 3D
    const raycaster = new THREE.Raycaster();
    const pointer = new THREE.Vector2();
    const dragPlane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
    const dragIntersect = new THREE.Vector3();
    let draggingTableId = null;
    let pointerDownPos = { x: 0, y: 0 };

    function updatePointer(ev) {
        const rect = renderer.domElement.getBoundingClientRect();
        pointer.x = ((ev.clientX - rect.left) / rect.width) * 2 - 1;
        pointer.y = -((ev.clientY - rect.top) / rect.height) * 2 + 1;
        return rect;
    }

    function detectZoneByCoords(x, z) {
        if (x < 0) return 'Tầng 1';
        return z < 1.3 ? 'Tầng 2' : 'Sân vườn';
    }

    renderer.domElement.addEventListener('pointerdown', (ev) => {
        pointerDownPos = { x: ev.clientX, y: ev.clientY };
        updatePointer(ev);
        raycaster.setFromCamera(pointer, camera);
        const hits = raycaster.intersectObjects(pickableHitboxes, false);

        if (hits.length > 0 && editable && dragModeEnabled) {
            draggingTableId = hits[0].object.userData.tableId;
            controls.enabled = false;
            renderer.domElement.style.cursor = 'grabbing';
        }
    });

    renderer.domElement.addEventListener('pointermove', (ev) => {
        const rect = updatePointer(ev);
        raycaster.setFromCamera(pointer, camera);

        if (draggingTableId !== null && editable && dragModeEnabled) {
            if (raycaster.ray.intersectPlane(dragPlane, dragIntersect)) {
                const snappedX = Math.round(Math.max(-7.6, Math.min(7.6, dragIntersect.x)) * 5) / 5;
                const snappedZ = Math.round(Math.max(-4.8, Math.min(7.2, dragIntersect.z)) * 5) / 5;
                const grp = tableGroups.get(draggingTableId);
                if (grp) {
                    grp.position.set(snappedX, 0, snappedZ);
                }
            }
            return;
        }

        const hits = raycaster.intersectObjects(pickableHitboxes, false);
        if (hits.length > 0) {
            const tId = hits[0].object.userData.tableId;
            const t = currentTables.find(x => x.id === tId);
            renderer.domElement.style.cursor = (editable && dragModeEnabled) ? 'grab' : 'pointer';

            if (tooltip && t) {
                let extra = '';
                if (t.activeOrderCode) extra = `<br/><span class="text-warning">☕ Đơn đang mở: ${t.activeOrderCode}</span>`;
                else if (t.upcomingReservationInfo) extra = `<br/><span class="text-info">📅 ${t.upcomingReservationInfo}</span>`;
                else if (t.status === 0) extra = `<br/><span class="text-success">✓ Bàn trống – Click để chọn ngay</span>`;

                tooltip.innerHTML = `<strong>Bàn ${t.code}</strong> (${t.zone} • ${t.capacity} ghế)<br/>Trạng thái: <strong>${t.statusText}</strong>${extra}`;
                tooltip.style.left = `${ev.clientX - rect.left}px`;
                tooltip.style.top = `${ev.clientY - rect.top}px`;
                tooltip.style.display = 'block';
            }
        } else {
            renderer.domElement.style.cursor = 'default';
            if (tooltip) tooltip.style.display = 'none';
        }
    });

    renderer.domElement.addEventListener('pointerup', (ev) => {
        if (draggingTableId !== null && editable && dragModeEnabled) {
            const grp = tableGroups.get(draggingTableId);
            const tbl = currentTables.find(x => x.id === draggingTableId);
            if (grp && tbl) {
                tbl.posX = Number(grp.position.x.toFixed(2));
                tbl.posY = Number(grp.position.z.toFixed(2));
                tbl.zone = detectZoneByCoords(tbl.posX, tbl.posY);
                onPositionChanged(tbl);
            }
            draggingTableId = null;
            controls.enabled = true;
            renderer.domElement.style.cursor = 'grab';
            return;
        }

        const movedDist = Math.hypot(ev.clientX - pointerDownPos.x, ev.clientY - pointerDownPos.y);
        if (movedDist > 6) return;

        updatePointer(ev);
        raycaster.setFromCamera(pointer, camera);
        const hits = raycaster.intersectObjects(pickableHitboxes, false);
        if (hits.length > 0) {
            const tId = hits[0].object.userData.tableId;
            const tbl = currentTables.find(x => x.id === tId);
            if (!tbl) return;

            if (onlySelectAvailable && tbl.status !== 0) {
                const reason = tbl.upcomingReservationInfo
                    ? `Bàn ${tbl.code} đã có lịch đặt (${tbl.upcomingReservationInfo}). Vui lòng chọn bàn màu xanh lá hoặc đổi khung giờ khác.`
                    : `Bàn ${tbl.code} hiện đang ở trạng thái "${tbl.statusText}". Vui lòng chọn bàn màu xanh lá.`;
                window.DatMocRealtime?.showToast('Bàn đã có khách / lịch đặt', reason, 'warning');
                return;
            }

            selectedTableId = tbl.id;
            buildTablesScene();
            onSelectTable(tbl);
        }
    });

    let targetCam = null;
    let targetLook = null;

    function animate() {
        requestAnimationFrame(animate);
        if (targetCam && targetLook) {
            camera.position.lerp(targetCam, 0.09);
            controls.target.lerp(targetLook, 0.09);
            if (camera.position.distanceTo(targetCam) < 0.08) {
                targetCam = null;
                targetLook = null;
            }
        }
        controls.update();
        renderer.render(scene, camera);
    }
    animate();

    window.addEventListener('resize', () => {
        if (!container.clientWidth || !container.clientHeight) return;
        camera.aspect = container.clientWidth / container.clientHeight;
        camera.updateProjectionMatrix();
        renderer.setSize(container.clientWidth, container.clientHeight);
    });

    return {
        setTables(newTables) {
            currentTables = Array.isArray(newTables) ? [...newTables] : [];
            buildTablesScene();
        },
        selectTable(tableId) {
            selectedTableId = tableId;
            buildTablesScene();
        },
        setDragMode(enabled) {
            dragModeEnabled = !!enabled;
            gridHelper.visible = dragModeEnabled;
        },
        focusZone(zone) {
            if (zone === 'Tầng 1') {
                targetCam = new THREE.Vector3(-4.2, 10.2, 9.5);
                targetLook = new THREE.Vector3(-4.2, 0, 1.0);
            } else if (zone === 'Tầng 2') {
                targetCam = new THREE.Vector3(4.3, 9.2, 4.6);
                targetLook = new THREE.Vector3(4.3, 0, -2.2);
            } else if (zone === 'Sân vườn') {
                targetCam = new THREE.Vector3(4.3, 9.2, 11.5);
                targetLook = new THREE.Vector3(4.3, 0, 4.7);
            } else {
                targetCam = new THREE.Vector3(0, 14.2, 14.0);
                targetLook = new THREE.Vector3(0, 0, 1.0);
            }
        }
    };
}
