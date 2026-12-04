/* ==========================================================================
   THREE.JS MODULE 2: MÔ PHỎNG 3D LY ĐỒ UỐNG & BÁNH NGỌT TƯƠNG TÁC (/product/{id})
   Hỗ trợ hình dáng sát thực tế theo từng món (Bakery 4 kiểu riêng, Phin, Espresso,
   Bạc xỉu/Matcha 2 tầng, Trà trái cây có cam/sả/hoa, Sinh tố xoáy đỉnh)
   và biến đổi theo Size (S/M/L), Nóng/Lạnh, Mức đá (0-100%), Topping 3D
   ========================================================================== */
import * as THREE from '../lib/three/three.module.min.js';
import { OrbitControls } from '../lib/three/OrbitControls.js';

function detectPreset(productName, isBakery, allowIce) {
    const n = (productName || '').toLowerCase();
    if (isBakery) {
        if (n.includes('sừng bò') || n.includes('croissant')) return 'croissant';
        if (n.includes('tiramisu')) return 'tiramisu';
        if (n.includes('cheesecake') || n.includes('chanh dây')) return 'cheesecake';
        if (n.includes('bánh mì que') || n.includes('pate')) return 'banh-mi-que';
        return 'bakery-generic';
    }
    if (n.includes('espresso') || allowIce === false) return 'espresso';
    if (n.includes('caramel latte') || n.includes('latte nghệ thuật')) return 'caramel-latte';
    if (n.includes('cà phê đen')) return 'ca-phe-den';
    if (n.includes('cà phê sữa')) return 'ca-phe-sua';
    if (n.includes('bạc xỉu')) return 'bac-xiu';
    if (n.includes('cold brew')) return 'cold-brew';
    if (n.includes('trà đào')) return 'tra-dao';
    if (n.includes('trà vải')) return 'tra-vai';
    if (n.includes('sen vàng')) return 'tra-sen';
    if (n.includes('hoa nhài') || n.includes('lục trà')) return 'luc-tra';
    if (n.includes('đường đen')) return 'tra-sua-duong-den';
    if (n.includes('ô long rang')) return 'tra-sua-oolong';
    if (n.includes('matcha')) return 'matcha-latte';
    if (n.includes('khoai môn')) return 'tra-sua-khoai-mon';
    if (n.includes('cam vàng') || n.includes('nước ép cam')) return 'nuoc-ep-cam';
    if (n.includes('dưa hấu')) return 'nuoc-ep-dua-hau';
    if (n.includes('sinh tố')) return n.includes('bơ') ? 'sinh-to-bo' : 'sinh-to-xoai';
    return 'default';
}

export function initDrinkCustomizer3D(containerId, initialConfig) {
    const container = document.getElementById(containerId);
    if (!container) return null;

    const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    const state = {
        productName: initialConfig.productName || '',
        isBakery: !!initialConfig.isBakery,
        allowIce: initialConfig.allowIce !== false,
        liquidColor: initialConfig.liquidColor || '#6F4E37',
        sizeName: initialConfig.sizeName || 'M',
        temperature: initialConfig.temperature || (initialConfig.allowIce === false ? 'Nóng' : 'Lạnh'),
        icePercent: parseInt(initialConfig.iceLevel || '100', 10) || 100,
        toppings: initialConfig.toppings || []
    };

    const scene = new THREE.Scene();

    const width = container.clientWidth || 420;
    const height = container.clientHeight || 390;
    const camera = new THREE.PerspectiveCamera(38, width / height, 0.1, 50);
    camera.position.set(0, 2.35, 5.2);

    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setSize(width, height);
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.shadowMap.enabled = true;
    container.appendChild(renderer.domElement);

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.enablePan = false;
    controls.minDistance = 3.0;
    controls.maxDistance = 7.5;
    controls.maxPolarAngle = Math.PI / 1.95;
    controls.target.set(0, 1.0, 0);
    controls.autoRotate = !prefersReducedMotion;
    controls.autoRotateSpeed = 1.05;

    // Ánh sáng studio ấm F&B
    scene.add(new THREE.AmbientLight(0xfff7ed, 1.15));

    const keyLight = new THREE.DirectionalLight(0xffffff, 1.65);
    keyLight.position.set(4, 7, 5);
    keyLight.castShadow = true;
    scene.add(keyLight);

    const rimLight = new THREE.PointLight(0xffb36b, 1.25, 14);
    rimLight.position.set(-3.5, 3, -3);
    scene.add(rimLight);

    // Đế gỗ bàn trưng bày
    const coaster = new THREE.Mesh(
        new THREE.CylinderGeometry(1.38, 1.48, 0.14, 36),
        new THREE.MeshStandardMaterial({ color: 0x5c3c24, roughness: 0.65 })
    );
    coaster.position.y = -0.07;
    coaster.receiveShadow = true;
    scene.add(coaster);

    const modelGroup = new THREE.Group();
    scene.add(modelGroup);

    let steamPuffs = [];
    let iceMeshes = [];
    const targetScale = new THREE.Vector3(1, 1, 1);

    function clearModelGroup() {
        const disposedMats = new Set();
        modelGroup.traverse(obj => {
            if (obj.geometry) obj.geometry.dispose();
            if (obj.material) {
                const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                mats.forEach(m => {
                    if (!disposedMats.has(m)) {
                        disposedMats.add(m);
                        m.dispose();
                    }
                });
            }
        });
        while (modelGroup.children.length > 0) {
            modelGroup.remove(modelGroup.children[0]);
        }
        steamPuffs = [];
        iceMeshes = [];
    }

    function addPlate(radiusTop = 1.2, radiusBot = 0.88) {
        const plateMat = new THREE.MeshStandardMaterial({ color: 0xf7f1e7, roughness: 0.25 });
        const plate = new THREE.Mesh(new THREE.CylinderGeometry(radiusTop, radiusBot, 0.11, 36), plateMat);
        plate.position.y = 0.06;
        plate.castShadow = true;
        plate.receiveShadow = true;
        modelGroup.add(plate);

        const plateRim = new THREE.Mesh(
            new THREE.TorusGeometry(radiusTop - 0.03, 0.035, 10, 36),
            plateMat
        );
        plateRim.rotation.x = Math.PI / 2;
        plateRim.position.y = 0.11;
        modelGroup.add(plateRim);
        return plateMat;
    }

    function buildBakeryPreset(preset) {
        if (preset === 'croissant') {
            addPlate(1.25, 0.92);
            const pastryMat = new THREE.MeshStandardMaterial({ color: 0xc97b28, roughness: 0.52 });
            const seamMat = new THREE.MeshStandardMaterial({ color: 0x924d12, roughness: 0.6 });
            // 7 đốt cong tạo dáng bánh sừng bò lưỡi liềm
            const count = 7;
            for (let i = 0; i < count; i++) {
                const t = (i / (count - 1)) * 2 - 1; // -1 .. +1
                const angle = t * 0.95;
                const radius = 0.42 * Math.cos(t * 1.08) + 0.12;
                const x = Math.sin(angle) * 0.68;
                const z = -Math.cos(angle) * 0.36 + 0.22;
                const seg = new THREE.Mesh(new THREE.SphereGeometry(radius, 20, 16), pastryMat);
                seg.scale.set(0.85, 0.72, 1.08);
                seg.position.set(x, 0.16 + radius * 0.55, z);
                seg.rotation.y = -angle;
                seg.castShadow = true;
                modelGroup.add(seg);

                if (i < count - 1) {
                    const ring = new THREE.Mesh(new THREE.TorusGeometry(radius * 0.78, 0.025, 8, 18), seamMat);
                    ring.position.set(x * 0.95, 0.18 + radius * 0.55, z);
                    ring.rotation.y = Math.PI / 2 - angle;
                    modelGroup.add(ring);
                }
            }
            return;
        }

        if (preset === 'tiramisu') {
            addPlate(1.22, 0.9);
            const spongeMat = new THREE.MeshStandardMaterial({ color: 0x4b2a16, roughness: 0.75 });
            const creamMat = new THREE.MeshStandardMaterial({ color: 0xfff5e1, roughness: 0.48 });
            const cocoaMat = new THREE.MeshStandardMaterial({ color: 0x3b1b0d, roughness: 0.92 });
            const w = 1.24, d = 0.92;
            const layers = [
                { h: 0.18, y: 0.21, mat: spongeMat },
                { h: 0.2, y: 0.4, mat: creamMat },
                { h: 0.18, y: 0.59, mat: spongeMat },
                { h: 0.22, y: 0.79, mat: creamMat },
                { h: 0.06, y: 0.93, mat: cocoaMat }
            ];
            layers.forEach(l => {
                const box = new THREE.Mesh(new THREE.BoxGeometry(w, l.h, d), l.mat);
                box.position.y = l.y;
                box.castShadow = true;
                modelGroup.add(box);
            });
            return;
        }

        if (preset === 'cheesecake') {
            addPlate(1.2, 0.88);
            const shape = new THREE.Shape();
            shape.moveTo(-0.55, -0.45);
            shape.lineTo(0.75, 0);
            shape.lineTo(-0.55, 0.45);
            shape.closePath();

            const extrudeLayer = (depth, yPos, color, roughness) => {
                const geom = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: false });
                geom.rotateX(-Math.PI / 2);
                const mesh = new THREE.Mesh(geom, new THREE.MeshStandardMaterial({ color, roughness }));
                mesh.position.set(-0.08, yPos, 0);
                mesh.castShadow = true;
                modelGroup.add(mesh);
            };
            extrudeLayer(0.11, 0.12, 0xb87a3d, 0.8);   // Đế bánh quy
            extrudeLayer(0.42, 0.23, 0xfff3d4, 0.45);  // Lớp phô mai kem
            extrudeLayer(0.08, 0.65, 0xf59e0b, 0.16);  // Sốt chanh dây bóng

            const seedMat = new THREE.MeshStandardMaterial({ color: 0x261409, roughness: 0.3 });
            const seedCoords = [[-0.25, 0.12], [-0.1, -0.15], [0.15, 0.05], [-0.35, -0.05], [0.05, 0.16], [0.35, -0.02]];
            seedCoords.forEach(([sx, sz]) => {
                const seed = new THREE.Mesh(new THREE.SphereGeometry(0.032, 8, 8), seedMat);
                seed.scale.set(1.3, 0.6, 0.8);
                seed.position.set(sx - 0.08, 0.74, sz);
                modelGroup.add(seed);
            });
            return;
        }

        if (preset === 'banh-mi-que') {
            const plateMat = new THREE.MeshStandardMaterial({ color: 0xf7f1e7, roughness: 0.25 });
            const rectPlate = new THREE.Mesh(new THREE.BoxGeometry(2.35, 0.1, 0.86), plateMat);
            rectPlate.position.y = 0.07;
            rectPlate.castShadow = true;
            modelGroup.add(rectPlate);

            const breadMat = new THREE.MeshStandardMaterial({ color: 0xd48b37, roughness: 0.62 });
            const loaf = new THREE.Mesh(new THREE.CapsuleGeometry(0.22, 1.55, 8, 20), breadMat);
            loaf.rotation.z = Math.PI / 2;
            loaf.rotation.y = 0.12;
            loaf.scale.set(0.78, 1, 1.05);
            loaf.position.set(0, 0.28, 0);
            loaf.castShadow = true;
            modelGroup.add(loaf);

            const pate = new THREE.Mesh(
                new THREE.BoxGeometry(1.58, 0.09, 0.13),
                new THREE.MeshStandardMaterial({ color: 0x7c361d, roughness: 0.5 })
            );
            pate.position.set(0, 0.36, 0.06);
            pate.rotation.y = 0.12;
            modelGroup.add(pate);
            return;
        }

        // Mẫu bánh ngọt mặc định
        addPlate();
        const cakeBase = new THREE.Mesh(
            new THREE.CylinderGeometry(0.68, 0.72, 0.56, 28),
            new THREE.MeshStandardMaterial({ color: new THREE.Color(state.liquidColor), roughness: 0.58 })
        );
        cakeBase.position.y = 0.42;
        cakeBase.castShadow = true;
        modelGroup.add(cakeBase);
    }

    function addSteam(startY) {
        for (let i = 0; i < 6; i++) {
            const puff = new THREE.Mesh(
                new THREE.SphereGeometry(0.1 + (i % 2) * 0.035, 10, 10),
                new THREE.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0.35 })
            );
            puff.position.set((Math.random() - 0.5) * 0.4, startY + i * 0.16, (Math.random() - 0.5) * 0.4);
            modelGroup.add(puff);
            steamPuffs.push({ mesh: puff, seed: i * 1.1, baseY: startY });
        }
    }

    function buildHotCup(preset) {
        const ceramicMat = new THREE.MeshStandardMaterial({ color: 0xf6efe6, roughness: 0.24 });
        const isEspresso = preset === 'espresso';
        const hasSaucer = isEspresso || preset === 'caramel-latte';

        const rTop = isEspresso ? 0.58 : 0.78;
        const rBot = isEspresso ? 0.42 : 0.58;
        const cupH = isEspresso ? 1.05 : 1.52;
        const offsetY = hasSaucer ? 0.13 : 0.02;

        if (hasSaucer) {
            const saucer = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop + 0.42, rBot + 0.16, 0.1, 36),
                ceramicMat
            );
            saucer.position.y = 0.06;
            saucer.castShadow = true;
            saucer.receiveShadow = true;
            modelGroup.add(saucer);
        }

        const mugBody = new THREE.Mesh(new THREE.CylinderGeometry(rTop, rBot, cupH, 32, 1, true), ceramicMat);
        mugBody.material.side = THREE.DoubleSide;
        mugBody.position.y = offsetY + cupH / 2;
        mugBody.castShadow = true;
        modelGroup.add(mugBody);

        const mugBottom = new THREE.Mesh(new THREE.CircleGeometry(rBot, 32), ceramicMat);
        mugBottom.rotation.x = -Math.PI / 2;
        mugBottom.position.y = offsetY + 0.01;
        modelGroup.add(mugBottom);

        if (!hasSaucer) {
            const sleeve = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop * 0.94, rBot * 1.08, 0.48, 32),
                new THREE.MeshStandardMaterial({ color: 0x6f4e37, roughness: 0.75 })
            );
            sleeve.position.y = offsetY + cupH * 0.48;
            modelGroup.add(sleeve);
        }

        const handle = new THREE.Mesh(
            new THREE.TorusGeometry(isEspresso ? 0.26 : 0.36, isEspresso ? 0.06 : 0.075, 12, 24, Math.PI),
            ceramicMat
        );
        handle.rotation.z = -Math.PI / 2;
        handle.position.set(rTop - 0.06, offsetY + cupH * 0.54, 0);
        modelGroup.add(handle);

        const hasExtraEspresso = state.toppings.some(t => t.toLowerCase().includes('espresso'));
        const baseCol = new THREE.Color(isEspresso ? '#b86e2e' : state.liquidColor);
        if (hasExtraEspresso) baseCol.multiplyScalar(0.75);

        const liquid = new THREE.Mesh(
            new THREE.CylinderGeometry(rTop - 0.04, rBot - 0.02, cupH * 0.86, 32),
            new THREE.MeshStandardMaterial({ color: baseCol, roughness: isEspresso ? 0.42 : 0.25 })
        );
        liquid.position.y = offsetY + cupH * 0.44;
        modelGroup.add(liquid);

        // Họa tiết Latte Art + Caramel hoặc Crema Espresso
        if (preset === 'caramel-latte') {
            const artMat = new THREE.MeshStandardMaterial({ color: 0xfff8ed, roughness: 0.45 });
            const foamTop = new THREE.Mesh(new THREE.CircleGeometry(rTop - 0.05, 32), artMat);
            foamTop.rotation.x = -Math.PI / 2;
            foamTop.position.y = offsetY + cupH * 0.875;
            modelGroup.add(foamTop);

            const caramelMat = new THREE.MeshStandardMaterial({ color: 0xc8782a, roughness: 0.2 });
            for (let c = -2; c <= 2; c++) {
                const drizzle = new THREE.Mesh(new THREE.BoxGeometry((rTop - 0.14) * 1.4, 0.015, 0.03), caramelMat);
                drizzle.position.set(0, offsetY + cupH * 0.885, c * 0.17);
                modelGroup.add(drizzle);
            }
        }

        const hasFoam = state.toppings.some(t => t.toLowerCase().includes('kem') || t.toLowerCase().includes('macchiato'));
        if (hasFoam) {
            const foam = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop - 0.03, rTop - 0.04, 0.18, 32),
                new THREE.MeshStandardMaterial({ color: 0xfffbeb, roughness: 0.5 })
            );
            foam.position.y = offsetY + cupH * 0.92;
            modelGroup.add(foam);
        }

        addSteam(offsetY + cupH + 0.12);
    }

    function addCitrusAndLemongrass(rTop, liquidTopY, includeOrange, includeLemongrass) {
        if (includeOrange) {
            const orangeGroup = new THREE.Group();
            const rind = new THREE.Mesh(
                new THREE.CylinderGeometry(0.32, 0.32, 0.05, 18, 1, false, 0, Math.PI),
                new THREE.MeshStandardMaterial({ color: 0xf97316, roughness: 0.45 })
            );
            const pulp = new THREE.Mesh(
                new THREE.CylinderGeometry(0.27, 0.27, 0.06, 18, 1, false, 0.06, Math.PI - 0.12),
                new THREE.MeshStandardMaterial({ color: 0xfbbf24, roughness: 0.3 })
            );
            orangeGroup.add(rind, pulp);
            orangeGroup.position.set(-0.22, liquidTopY + 0.18, -0.05);
            orangeGroup.rotation.set(Math.PI / 2, 0.25, -0.2);
            modelGroup.add(orangeGroup);
        }

        if (includeLemongrass) {
            const stalk = new THREE.Mesh(
                new THREE.CylinderGeometry(0.055, 0.085, 2.05, 12),
                new THREE.MeshStandardMaterial({ color: 0xa3c962, roughness: 0.55 })
            );
            stalk.position.set(0.3, liquidTopY - 0.35, 0.12);
            stalk.rotation.z = -0.22;
            modelGroup.add(stalk);
        }
    }

    function buildColdGlass(preset) {
        const isSmoothie = preset === 'sinh-to-bo' || preset === 'sinh-to-xoai';
        const isLowGlass = preset === 'ca-phe-den' || preset === 'ca-phe-sua';
        const isRoundedGlass = preset === 'tra-vai' || preset === 'luc-tra';

        const rTop = isLowGlass ? 0.82 : isRoundedGlass ? 0.72 : 0.82;
        const rBot = isLowGlass ? 0.68 : isRoundedGlass ? 0.56 : 0.56;
        const glassH = isLowGlass ? 1.55 : isRoundedGlass ? 1.72 : 2.08;
        const liqH = glassH * 0.83;

        const glassMat = new THREE.MeshPhysicalMaterial({
            color: 0xffffff,
            transparent: true,
            opacity: 0.28,
            roughness: 0.08,
            metalness: 0.05,
            side: THREE.DoubleSide
        });

        const cupOuter = new THREE.Mesh(new THREE.CylinderGeometry(rTop, rBot, glassH, 32, 1, true), glassMat);
        cupOuter.position.y = glassH / 2 + 0.02;
        cupOuter.castShadow = true;
        modelGroup.add(cupOuter);

        const glassBase = new THREE.Mesh(
            new THREE.CylinderGeometry(rBot, rBot * 0.96, 0.12, 32),
            glassMat
        );
        glassBase.position.y = 0.07;
        modelGroup.add(glassBase);

        const rim = new THREE.Mesh(
            new THREE.TorusGeometry(rTop, 0.024, 10, 32),
            new THREE.MeshStandardMaterial({ color: 0xffffff, transparent: true, opacity: 0.65 })
        );
        rim.rotation.x = Math.PI / 2;
        rim.position.y = glassH + 0.02;
        modelGroup.add(rim);

        // Màu chất lỏng cơ sở + điều chỉnh theo topping Espresso / Yến mạch
        const hasExtraEspresso = state.toppings.some(t => t.toLowerCase().includes('espresso'));
        const hasOatmilk = state.toppings.some(t => t.toLowerCase().includes('yến mạch') || t.toLowerCase().includes('oat'));
        const liqColor = new THREE.Color(state.liquidColor);
        if (hasExtraEspresso) liqColor.multiplyScalar(0.72);
        if (hasOatmilk) liqColor.lerp(new THREE.Color(0xf3e5d0), 0.32);

        const isLayeredTop =
            preset === 'ca-phe-sua' ||
            preset === 'bac-xiu' ||
            preset === 'matcha-latte' ||
            preset === 'tra-sua-khoai-mon';

        if (isLayeredTop) {
            const splitRatio = preset === 'bac-xiu' ? 0.68 : (preset === 'ca-phe-sua' ? 0.26 : (preset === 'tra-sua-khoai-mon' ? 0.28 : 0.55));
            const botH = liqH * splitRatio;
            const topH = liqH - botH;
            const midR = THREE.MathUtils.lerp(rBot - 0.03, rTop - 0.05, splitRatio);

            const botColor =
                preset === 'tra-sua-khoai-mon' ? 0x8d6992 :
                preset === 'ca-phe-sua' ? 0xf2e3c6 : 0xf7f2e8;
            const topColor =
                preset === 'bac-xiu' ? 0xc07e46 :
                preset === 'ca-phe-sua' ? 0x5c3419 :
                preset === 'matcha-latte' ? 0x4d7c0f : 0xc4a6c9;

            const botMesh = new THREE.Mesh(
                new THREE.CylinderGeometry(midR, rBot - 0.03, botH, 28),
                new THREE.MeshStandardMaterial({ color: botColor, roughness: 0.28 })
            );
            botMesh.position.y = 0.13 + botH / 2;
            modelGroup.add(botMesh);

            const topMesh = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop - 0.05, midR, topH, 28),
                new THREE.MeshStandardMaterial({ color: topColor, roughness: 0.22 })
            );
            topMesh.position.y = 0.13 + botH + topH / 2;
            modelGroup.add(topMesh);
        } else {
            const liquidMesh = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop - 0.05, rBot - 0.03, liqH, 32),
                new THREE.MeshStandardMaterial({
                    color: liqColor,
                    roughness: isSmoothie ? 0.55 : 0.2,
                    transparent: !isSmoothie,
                    opacity: isSmoothie ? 1.0 : 0.88
                })
            );
            liquidMesh.position.y = 0.13 + liqH / 2;
            modelGroup.add(liquidMesh);
        }

        const liquidTopY = 0.13 + liqH;

        // Phin cà phê Inox đặt trên ly cho Cà Phê Đen Đá Mộc
        if (preset === 'ca-phe-den') {
            const steelMat = new THREE.MeshStandardMaterial({ color: 0xcbd5e1, metalness: 0.82, roughness: 0.22 });
            const phinSaucer = new THREE.Mesh(new THREE.CylinderGeometry(0.92, 0.88, 0.04, 28), steelMat);
            phinSaucer.position.y = glassH + 0.04;
            const phinBody = new THREE.Mesh(new THREE.CylinderGeometry(0.58, 0.5, 0.62, 28), steelMat);
            phinBody.position.y = glassH + 0.36;
            const phinLid = new THREE.Mesh(new THREE.CylinderGeometry(0.6, 0.6, 0.05, 28), steelMat);
            phinLid.position.y = glassH + 0.69;
            const phinKnob = new THREE.Mesh(new THREE.SphereGeometry(0.07, 12, 12), steelMat);
            phinKnob.position.y = glassH + 0.75;
            modelGroup.add(phinSaucer, phinBody, phinLid, phinKnob);
        }

        // Chóp xoáy kem sinh tố & ẩn ống hút / đá cho Sinh tố
        if (isSmoothie) {
            const swirlMat = new THREE.MeshStandardMaterial({ color: liqColor, roughness: 0.45 });
            const cone = new THREE.Mesh(new THREE.ConeGeometry(rTop * 0.52, 0.34, 24), swirlMat);
            cone.position.y = liquidTopY + 0.14;
            const ring1 = new THREE.Mesh(new THREE.TorusGeometry(rTop * 0.42, 0.08, 10, 24), swirlMat);
            ring1.rotation.x = Math.PI / 2;
            ring1.position.y = liquidTopY + 0.01;
            modelGroup.add(cone, ring1);
        }

        // Vân đường đen quanh thành ly
        if (preset === 'tra-sua-duong-den') {
            const syrupMat = new THREE.MeshStandardMaterial({ color: 0x451a03, roughness: 0.25 });
            for (let s = 0; s < 5; s++) {
                const a = (s / 5) * Math.PI * 2;
                const streak = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.04, liqH * 0.72, 8), syrupMat);
                const rMid = (rTop + rBot) / 2 - 0.05;
                streak.position.set(Math.cos(a) * rMid, 0.13 + liqH * 0.44, Math.sin(a) * rMid);
                streak.rotation.set(0.08, a, 0.18);
                modelGroup.add(streak);
            }
        }

        // Hạt sen dưới đáy ly Ô Long Sen Vàng
        if (preset === 'tra-sen') {
            const lotusMat = new THREE.MeshStandardMaterial({ color: 0xfde68a, roughness: 0.4 });
            for (let l = 0; l < 12; l++) {
                const a = l * 1.15;
                const rad = 0.14 + (l % 3) * 0.11;
                const seed = new THREE.Mesh(new THREE.SphereGeometry(0.095, 10, 10), lotusMat);
                seed.scale.set(1.0, 0.82, 1.2);
                seed.position.set(Math.cos(a) * rad, 0.22 + Math.floor(l / 6) * 0.13, Math.sin(a) * rad);
                modelGroup.add(seed);
            }
        }

        // Quả vải + cánh hoa hồng cho Trà Vải Hoa Hồng
        if (preset === 'tra-vai') {
            const lycheeMat = new THREE.MeshStandardMaterial({ color: 0xfff8f0, roughness: 0.25, transparent: true, opacity: 0.86 });
            for (let v = 0; v < 3; v++) {
                const a = v * 2.1;
                const lychee = new THREE.Mesh(new THREE.SphereGeometry(0.19, 14, 14), lycheeMat);
                lychee.position.set(Math.cos(a) * 0.22, 0.42 + v * 0.2, Math.sin(a) * 0.22);
                modelGroup.add(lychee);
            }
            const petalMat = new THREE.MeshStandardMaterial({ color: 0xf43f5e, roughness: 0.4, side: THREE.DoubleSide });
            for (let rp = 0; rp < 3; rp++) {
                const petal = new THREE.Mesh(new THREE.CircleGeometry(0.11, 10), petalMat);
                petal.rotation.set(-Math.PI / 2 + 0.2, 0, rp);
                petal.position.set((rp - 1) * 0.16, liquidTopY + 0.03, (rp % 2 - 0.5) * 0.15);
                modelGroup.add(petal);
            }
        }

        // Lá trà xanh & hoa nhài cho Lục Trà Hoa Nhài
        if (preset === 'luc-tra') {
            const leafMat = new THREE.MeshStandardMaterial({ color: 0x4d7c0f, roughness: 0.55, side: THREE.DoubleSide });
            for (let lf = 0; lf < 6; lf++) {
                const leaf = new THREE.Mesh(new THREE.BoxGeometry(0.18, 0.02, 0.07), leafMat);
                leaf.position.set((Math.random() - 0.5) * 0.45, 0.24 + lf * 0.04, (Math.random() - 0.5) * 0.45);
                leaf.rotation.set(0.3 * lf, lf, 0.2);
                modelGroup.add(leaf);
            }
            const flowerMat = new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.35 });
            for (let fl = 0; fl < 3; fl++) {
                const flw = new THREE.Mesh(new THREE.DodecahedronGeometry(0.08, 0), flowerMat);
                flw.scale.set(1, 0.45, 1);
                flw.position.set((fl - 1) * 0.22, liquidTopY + 0.02, (fl % 2 - 0.5) * 0.18);
                modelGroup.add(flw);
            }
        }

        // Lá bạc hà cho Nước Ép Dưa Hấu Bạc Hà
        if (preset === 'nuoc-ep-dua-hau') {
            const mintMat = new THREE.MeshStandardMaterial({ color: 0x16a34a, roughness: 0.45 });
            for (let m = 0; m < 3; m++) {
                const mint = new THREE.Mesh(new THREE.SphereGeometry(0.1, 8, 8), mintMat);
                mint.scale.set(1.5, 0.25, 0.9);
                mint.position.set(0.12 * (m - 1), liquidTopY + 0.05, 0.06 * m);
                mint.rotation.set(0.25, m * 1.1, 0.2);
                modelGroup.add(mint);
            }
        }

        // Lát cam + cây sả cho Cold Brew Cam Sả / Trà Đào Cam Sả
        if (preset === 'cold-brew' || preset === 'tra-dao') {
            addCitrusAndLemongrass(rTop, liquidTopY, true, true);
        }

        // Ống hút (chỉ hiện cho đồ uống đá thông thường trừ sinh tố/nước ép/cà phê phin)
        const showStraw = !isSmoothie && preset !== 'ca-phe-den' && preset !== 'nuoc-ep-cam' && preset !== 'nuoc-ep-dua-hau';
        if (showStraw) {
            const straw = new THREE.Mesh(
                new THREE.CylinderGeometry(0.048, 0.048, glassH + 0.45, 14),
                new THREE.MeshStandardMaterial({ color: 0x3b2314, roughness: 0.5 })
            );
            straw.position.set(0.22, glassH * 0.64, 0.08);
            straw.rotation.z = -0.14;
            modelGroup.add(straw);
        }

        // Đá viên 3D nổi theo đúng tỉ lệ 0 / 30 / 50 / 70 / 100% (ẩn mặc định ở Sinh tố / Nước ép cam-dưa hấu)
        const skipIce = isSmoothie || preset === 'nuoc-ep-cam' || preset === 'nuoc-ep-dua-hau';
        const iceCount = skipIce ? 0 : Math.round((Math.max(0, Math.min(100, state.icePercent)) / 100) * 10);
        if (iceCount > 0) {
            const iceMat = new THREE.MeshPhysicalMaterial({
                color: 0xe8f7ff,
                transparent: true,
                opacity: 0.68,
                roughness: 0.12
            });

            for (let i = 0; i < iceCount; i++) {
                const cube = new THREE.Mesh(new THREE.BoxGeometry(0.23, 0.21, 0.23), iceMat);
                const angle = (i / Math.max(1, iceCount)) * Math.PI * 2 + (i % 2) * 0.4;
                const r = (i % 3 === 0) ? 0.14 : rTop * 0.42;
                const yPos = (liquidTopY - 0.14) - Math.floor(i / 5) * 0.22;
                cube.position.set(Math.cos(angle) * r, yPos, Math.sin(angle) * r);
                cube.rotation.set(i * 0.5, i * 0.8, i * 0.3);
                modelGroup.add(cube);
                iceMeshes.push({ mesh: cube, baseY: yPos, phase: i * 0.9 });
            }
        }

        // Topping Trân châu đen / trắng / Thạch (mặc định có trân châu đen cho Trà sữa Đường đen)
        const hasBlackBoba = state.toppings.some(t => t.toLowerCase().includes('trân châu đen')) || preset === 'tra-sua-duong-den';
        const hasWhiteBoba = state.toppings.some(t => t.toLowerCase().includes('trân châu trắng'));
        const hasJelly = state.toppings.some(t => t.toLowerCase().includes('thạch'));

        if (hasBlackBoba || hasWhiteBoba) {
            const pearlsCount = 20;
            for (let p = 0; p < pearlsCount; p++) {
                const isWhite = hasWhiteBoba && (!hasBlackBoba || p % 2 === 1);
                const pearl = new THREE.Mesh(
                    new THREE.SphereGeometry(0.08, 10, 10),
                    new THREE.MeshStandardMaterial({
                        color: isWhite ? 0xfff8eb : 0x1a0f0a,
                        roughness: 0.15,
                        transparent: isWhite,
                        opacity: isWhite ? 0.85 : 1.0
                    })
                );
                const a = p * 1.45;
                const rad = 0.11 + (p % 4) * 0.1;
                pearl.position.set(Math.cos(a) * rad, 0.22 + Math.floor(p / 9) * 0.12, Math.sin(a) * rad);
                modelGroup.add(pearl);
            }
        }

        if (hasJelly) {
            const jellyMat = new THREE.MeshStandardMaterial({ color: 0x3b1e0e, roughness: 0.2 });
            for (let j = 0; j < 10; j++) {
                const jCube = new THREE.Mesh(new THREE.BoxGeometry(0.13, 0.11, 0.13), jellyMat);
                const a = j * 0.9;
                jCube.position.set(Math.cos(a) * 0.3, 0.36 + (j % 2) * 0.12, Math.sin(a) * 0.3);
                jCube.rotation.set(j, j * 0.4, 0);
                modelGroup.add(jCube);
            }
        }

        // Topping Đào miếng (mặc định có ở Trà Đào Cam Sả hoặc khi chọn Topping Đào)
        const hasPeach = state.toppings.some(t => t.toLowerCase().includes('đào')) || preset === 'tra-dao';
        if (hasPeach) {
            const peachMat = new THREE.MeshStandardMaterial({ color: 0xf59e0b, roughness: 0.35 });
            for (let k = 0; k < 3; k++) {
                const wedge = new THREE.Mesh(new THREE.CylinderGeometry(0.21, 0.21, 0.08, 12, 1, false, 0, Math.PI * 0.8), peachMat);
                const a = (k / 3) * Math.PI * 2;
                wedge.position.set(Math.cos(a) * 0.32, liquidTopY - 0.12, Math.sin(a) * 0.32);
                wedge.rotation.set(0.4, a, 0.3);
                modelGroup.add(wedge);
            }
        }

        // Topping Kem phô mai Macchiato (mặc định có ở Trà Ô Long Sen Vàng Macchiato hoặc khi chọn Topping Kem)
        const hasFoam = state.toppings.some(t => t.toLowerCase().includes('kem') || t.toLowerCase().includes('macchiato')) || preset === 'tra-sen';
        if (hasFoam) {
            const foam = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop - 0.03, rTop - 0.05, 0.24, 32),
                new THREE.MeshStandardMaterial({ color: 0xfffbeb, roughness: 0.48 })
            );
            foam.position.y = liquidTopY + 0.08;
            modelGroup.add(foam);
        }
    }

    function rebuildModel() {
        clearModelGroup();

        const sLower = (state.sizeName || 'M').toUpperCase();
        if (sLower === 'S') targetScale.set(0.88, 0.84, 0.88);
        else if (sLower === 'L' || sLower.includes('COMBO')) targetScale.set(1.1, 1.15, 1.1);
        else targetScale.set(1.0, 1.0, 1.0);

        const preset = detectPreset(state.productName, state.isBakery, state.allowIce);

        if (state.isBakery) {
            buildBakeryPreset(preset);
            return;
        }

        const isHot = (state.temperature || '').toLowerCase().includes('nóng') || !state.allowIce;
        if (isHot) {
            buildHotCup(preset);
        } else {
            buildColdGlass(preset);
        }
    }

    rebuildModel();

    const clock = new THREE.Clock();
    function animate() {
        requestAnimationFrame(animate);
        const t = clock.getElapsedTime();

        modelGroup.scale.lerp(targetScale, 0.1);

        if (!prefersReducedMotion) {
            steamPuffs.forEach(p => {
                const c = (t * 0.45 + p.seed) % 1;
                p.mesh.position.y = (p.baseY || 1.6) + c * 0.72;
                p.mesh.material.opacity = Math.sin(c * Math.PI) * 0.42;
            });

            iceMeshes.forEach(ic => {
                ic.mesh.position.y = ic.baseY + Math.sin(t * 1.8 + ic.phase) * 0.024;
            });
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
        updateCustomization(patch) {
            Object.assign(state, patch);
            rebuildModel();
        }
    };
}
