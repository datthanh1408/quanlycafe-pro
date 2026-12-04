/* ==========================================================================
   THREE.JS MODULE 2: MÔ PHỎNG 3D LY ĐỒ UỐNG & BÁNH NGỌT TƯƠNG TÁC (/product/{id})
   Sửa triệt để lỗi depth-write kính trong suốt & nâng cấp CanvasTexture cho từng món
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

function makeCanvasTexture(size, drawFn) {
    const canvas = document.createElement('canvas');
    canvas.width = size;
    canvas.height = size;
    const ctx = canvas.getContext('2d');
    if (ctx) drawFn(ctx, size, size);
    const tex = new THREE.CanvasTexture(canvas);
    if ('SRGBColorSpace' in THREE) {
        tex.colorSpace = THREE.SRGBColorSpace;
    }
    tex.wrapS = THREE.RepeatWrapping;
    tex.wrapT = THREE.ClampToEdgeWrapping;
    tex.needsUpdate = true;
    return tex;
}

function buildSideTextureForPreset(preset, baseColorHex) {
    if (preset === 'tra-sua-duong-den') {
        return {
            topHex: '#E5BF92',
            botHex: '#3B1706',
            tex: makeCanvasTexture(256, (ctx, w, h) => {
                const baseGrad = ctx.createLinearGradient(0, 0, 0, h);
                baseGrad.addColorStop(0, '#E8C59B');
                baseGrad.addColorStop(0.68, '#DDB280');
                baseGrad.addColorStop(0.86, '#7C3A14');
                baseGrad.addColorStop(1, '#3B1706');
                ctx.fillStyle = baseGrad;
                ctx.fillRect(0, 0, w, h);

                // Vân đường đen chảy mềm tự nhiên quanh thành ly
                ctx.strokeStyle = 'rgba(72, 26, 6, 0.78)';
                ctx.lineCap = 'round';
                const waveCount = 7;
                for (let i = 0; i < waveCount; i++) {
                    const x0 = (i + 0.5) * (w / waveCount);
                    ctx.lineWidth = 7 + (i % 3) * 4;
                    ctx.beginPath();
                    ctx.moveTo(x0, h * 0.14 + (i % 2) * 18);
                    ctx.bezierCurveTo(
                        x0 - 18, h * 0.36,
                        x0 + 20, h * 0.58,
                        x0 - 6, h * 0.88
                    );
                    ctx.stroke();

                    ctx.strokeStyle = 'rgba(138, 66, 22, 0.5)';
                    ctx.lineWidth = 3;
                    ctx.beginPath();
                    ctx.moveTo(x0 + 10, h * 0.25);
                    ctx.quadraticCurveTo(x0 - 10, h * 0.52, x0 + 8, h * 0.84);
                    ctx.stroke();
                    ctx.strokeStyle = 'rgba(72, 26, 6, 0.78)';
                }
            })
        };
    }

    if (preset === 'ca-phe-sua') {
        return {
            topHex: '#623518',
            botHex: '#F3E3C4',
            tex: makeCanvasTexture(256, (ctx, w, h) => {
                const g = ctx.createLinearGradient(0, 0, 0, h);
                g.addColorStop(0, '#5A2E14');
                g.addColorStop(0.45, '#7A4826');
                g.addColorStop(0.72, '#CFA57A');
                g.addColorStop(0.84, '#F3E3C4');
                g.addColorStop(1, '#EFE0BE');
                ctx.fillStyle = g;
                ctx.fillRect(0, 0, w, h);

                ctx.fillStyle = 'rgba(243, 227, 196, 0.42)';
                for (let i = 0; i < 6; i++) {
                    const x = (i + 0.5) * (w / 6);
                    ctx.beginPath();
                    ctx.ellipse(x, h * 0.72, 16, 26, (i % 2 === 0 ? 0.3 : -0.3), 0, Math.PI * 2);
                    ctx.fill();
                }
            })
        };
    }

    if (preset === 'bac-xiu') {
        return {
            topHex: '#C57F3F',
            botHex: '#FAF3E4',
            tex: makeCanvasTexture(256, (ctx, w, h) => {
                const g = ctx.createLinearGradient(0, 0, 0, h);
                g.addColorStop(0, '#C57F3F');
                g.addColorStop(0.24, '#D69B62');
                g.addColorStop(0.4, '#F7EFE0');
                g.addColorStop(1, '#FAF3E4');
                ctx.fillStyle = g;
                ctx.fillRect(0, 0, w, h);

                ctx.fillStyle = 'rgba(197, 127, 63, 0.35)';
                for (let i = 0; i < 8; i++) {
                    const x = (i + 0.4) * (w / 8);
                    ctx.beginPath();
                    ctx.moveTo(x - 10, h * 0.25);
                    ctx.quadraticCurveTo(x, h * 0.46, x + 10, h * 0.26);
                    ctx.fill();
                }
            })
        };
    }

    if (preset === 'matcha-latte') {
        return {
            topHex: '#4F7F16',
            botHex: '#F5EFE2',
            tex: makeCanvasTexture(256, (ctx, w, h) => {
                const g = ctx.createLinearGradient(0, 0, 0, h);
                g.addColorStop(0, '#4E7D15');
                g.addColorStop(0.4, '#5E9121');
                g.addColorStop(0.58, '#DFEAD1');
                g.addColorStop(0.72, '#F5EFE2');
                g.addColorStop(1, '#F3ECDD');
                ctx.fillStyle = g;
                ctx.fillRect(0, 0, w, h);

                ctx.fillStyle = 'rgba(79, 127, 22, 0.28)';
                for (let i = 0; i < 6; i++) {
                    const x = (i + 0.5) * (w / 6);
                    ctx.beginPath();
                    ctx.ellipse(x, h * 0.54, 15, 22, 0.2, 0, Math.PI * 2);
                    ctx.fill();
                }
            })
        };
    }

    if (preset === 'tra-sua-khoai-mon') {
        return {
            topHex: '#D5BBD9',
            botHex: '#93669B',
            tex: makeCanvasTexture(256, (ctx, w, h) => {
                const g = ctx.createLinearGradient(0, 0, 0, h);
                g.addColorStop(0, '#D7BEDB');
                g.addColorStop(0.68, '#CCAED0');
                g.addColorStop(0.82, '#A478AC');
                g.addColorStop(1, '#8E6196');
                ctx.fillStyle = g;
                ctx.fillRect(0, 0, w, h);

                // Tạo vân khoai môn nghiền tự nhiên ở đáy ly
                ctx.fillStyle = 'rgba(120, 74, 130, 0.45)';
                for (let i = 0; i < 18; i++) {
                    const cx = ((i * 37) % w);
                    const cy = h * (0.76 + (i % 5) * 0.045);
                    ctx.beginPath();
                    ctx.ellipse(cx, cy, 18, 9, (i % 3) * 0.4, 0, Math.PI * 2);
                    ctx.fill();
                }
            })
        };
    }

    return { topHex: baseColorHex, botHex: baseColorHex, tex: null };
}

function makeLatteArtTexture() {
    return makeCanvasTexture(256, (ctx, w, h) => {
        ctx.fillStyle = '#B8763C';
        ctx.fillRect(0, 0, w, h);

        // Vòng kem trắng Rosetta ở giữa
        const cx = w / 2, cy = h / 2;
        ctx.fillStyle = '#FFF9F0';
        for (let i = 0; i < 5; i++) {
            const y = cy - 42 + i * 21;
            const span = 52 - Math.abs(i - 2) * 11;
            ctx.beginPath();
            ctx.ellipse(cx, y, span, 11, 0, 0, Math.PI * 2);
            ctx.fill();
        }
        // Sọc caramel mảnh kéo dọc
        ctx.strokeStyle = '#C8782A';
        ctx.lineWidth = 4;
        for (let c = -2; c <= 2; c++) {
            ctx.beginPath();
            ctx.moveTo(cx + c * 22, cy - 68);
            ctx.quadraticCurveTo(cx + c * 16, cy, cx + c * 22, cy + 68);
            ctx.stroke();
        }
        // Trục giữa tạo hình lá Rosetta
        ctx.strokeStyle = '#9C541A';
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(cx, cy - 72);
        ctx.lineTo(cx, cy + 72);
        ctx.stroke();
    });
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

    scene.add(new THREE.AmbientLight(0xfff7ed, 1.18));

    const keyLight = new THREE.DirectionalLight(0xffffff, 1.65);
    keyLight.position.set(4, 7, 5);
    keyLight.castShadow = true;
    scene.add(keyLight);

    const rimLight = new THREE.PointLight(0xffb36b, 1.2, 14);
    rimLight.position.set(-3.5, 3, -3);
    scene.add(rimLight);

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
        const disposedTexs = new Set();
        modelGroup.traverse(obj => {
            if (obj.geometry) obj.geometry.dispose();
            if (obj.material) {
                const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                mats.forEach(m => {
                    if (m.map && !disposedTexs.has(m.map)) {
                        disposedTexs.add(m.map);
                        m.map.dispose();
                    }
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
            const pastryMat = new THREE.MeshStandardMaterial({ color: 0xc97b28, roughness: 0.54 });
            const goldenCreaseMat = new THREE.MeshStandardMaterial({ color: 0x9b5114, roughness: 0.62 });
            // 11 đốt gối khít tạo thân bánh sừng bò lưỡi liềm thuôn hai đầu
            const count = 11;
            for (let i = 0; i < count; i++) {
                const t = (i / (count - 1)) * 2 - 1; // -1 .. +1
                const angle = t * 1.05;
                const radius = 0.4 * Math.pow(Math.cos(t * 1.08), 0.72) + 0.08;
                const x = Math.sin(angle) * 0.72;
                const z = -Math.cos(angle) * 0.36 + 0.22;
                const seg = new THREE.Mesh(new THREE.SphereGeometry(radius, 20, 16), i % 2 === 0 ? pastryMat : goldenCreaseMat);
                seg.scale.set(0.72, 0.76, 1.05);
                seg.position.set(x, 0.14 + radius * 0.56, z);
                seg.rotation.y = -angle;
                seg.castShadow = true;
                modelGroup.add(seg);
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
            extrudeLayer(0.11, 0.12, 0xb87a3d, 0.8);
            extrudeLayer(0.42, 0.23, 0xfff3d4, 0.45);
            extrudeLayer(0.08, 0.65, 0xf59e0b, 0.16);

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
                new THREE.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0.35, depthWrite: false })
            );
            puff.position.set((Math.random() - 0.5) * 0.4, startY + i * 0.16, (Math.random() - 0.5) * 0.4);
            puff.renderOrder = 9;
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

        if (preset === 'caramel-latte') {
            const artTex = makeLatteArtTexture();
            const foamTop = new THREE.Mesh(
                new THREE.CircleGeometry(rTop - 0.045, 32),
                new THREE.MeshStandardMaterial({ map: artTex, roughness: 0.4 })
            );
            foamTop.rotation.x = -Math.PI / 2;
            foamTop.position.y = offsetY + cupH * 0.875;
            modelGroup.add(foamTop);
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
                new THREE.CylinderGeometry(0.28, 0.28, 0.045, 18, 1, false, 0, Math.PI),
                new THREE.MeshStandardMaterial({ color: 0xf97316, roughness: 0.45 })
            );
            const pulp = new THREE.Mesh(
                new THREE.CylinderGeometry(0.24, 0.24, 0.055, 18, 1, false, 0.06, Math.PI - 0.12),
                new THREE.MeshStandardMaterial({ color: 0xfbbf24, roughness: 0.3 })
            );
            orangeGroup.add(rind, pulp);
            orangeGroup.position.set(-rTop * 0.28, liquidTopY + 0.1, -0.05);
            orangeGroup.rotation.set(Math.PI / 2, 0.25, -0.2);
            orangeGroup.renderOrder = 7;
            modelGroup.add(orangeGroup);
        }

        if (includeLemongrass) {
            const stalk = new THREE.Mesh(
                new THREE.CylinderGeometry(0.05, 0.075, 1.9, 12),
                new THREE.MeshStandardMaterial({ color: 0xa3c962, roughness: 0.55 })
            );
            stalk.position.set(rTop * 0.34, liquidTopY - 0.36, 0.1);
            stalk.rotation.z = -0.22;
            stalk.renderOrder = 7;
            modelGroup.add(stalk);
        }
    }

    function buildColdGlass(preset) {
        const isSmoothie = preset === 'sinh-to-bo' || preset === 'sinh-to-xoai';
        const isLowGlass = preset === 'ca-phe-den' || preset === 'ca-phe-sua';
        const isRoundedGlass = preset === 'tra-vai' || preset === 'luc-tra';
        const isCreamyOpaque =
            isSmoothie ||
            preset === 'tra-sua-duong-den' ||
            preset === 'tra-sua-oolong' ||
            preset === 'tra-sua-khoai-mon' ||
            preset === 'bac-xiu' ||
            preset === 'matcha-latte' ||
            preset === 'ca-phe-sua' ||
            preset === 'nuoc-ep-cam' ||
            preset === 'nuoc-ep-dua-hau';

        const rTop = isLowGlass ? 0.8 : isRoundedGlass ? 0.72 : 0.82;
        const rBot = isLowGlass ? 0.66 : isRoundedGlass ? 0.56 : 0.56;
        const glassH = isLowGlass ? 1.45 : isRoundedGlass ? 1.72 : 2.06;
        const liqH = glassH * 0.84;
        const liqRTop = rTop - 0.045;
        const liqRBot = rBot - 0.035;
        const liqBaseY = 0.12;
        const liquidTopY = liqBaseY + liqH;

        // Vật liệu kính trong suốt: tắt depthWrite & render sau cùng (renderOrder = 10) để không che mất nước bên trong!
        const glassMat = new THREE.MeshPhysicalMaterial({
            color: 0xffffff,
            transparent: true,
            opacity: 0.22,
            roughness: 0.08,
            metalness: 0.05,
            depthWrite: false,
            side: THREE.DoubleSide
        });

        const cupOuter = new THREE.Mesh(new THREE.CylinderGeometry(rTop, rBot, glassH, 32, 1, true), glassMat);
        cupOuter.position.y = glassH / 2 + 0.02;
        cupOuter.renderOrder = 10;
        modelGroup.add(cupOuter);

        const glassBase = new THREE.Mesh(
            new THREE.CylinderGeometry(rBot, rBot * 0.96, 0.11, 32),
            glassMat
        );
        glassBase.position.y = 0.065;
        glassBase.renderOrder = 10;
        modelGroup.add(glassBase);

        const rim = new THREE.Mesh(
            new THREE.TorusGeometry(rTop, 0.024, 10, 32),
            new THREE.MeshStandardMaterial({ color: 0xffffff, transparent: true, opacity: 0.65, depthWrite: false })
        );
        rim.rotation.x = Math.PI / 2;
        rim.position.y = glassH + 0.02;
        rim.renderOrder = 11;
        modelGroup.add(rim);

        // Điều chỉnh màu chất lỏng theo topping Espresso / Yến mạch
        const hasExtraEspresso = state.toppings.some(t => t.toLowerCase().includes('espresso'));
        const hasOatmilk = state.toppings.some(t => t.toLowerCase().includes('yến mạch') || t.toLowerCase().includes('oat'));
        const liqColor = new THREE.Color(state.liquidColor);
        if (hasExtraEspresso) liqColor.multiplyScalar(0.76);
        if (hasOatmilk) liqColor.lerp(new THREE.Color(0xf3e5d0), 0.32);

        const texInfo = buildSideTextureForPreset(preset, '#' + liqColor.getHexString());
        const liquidGeom = new THREE.CylinderGeometry(liqRTop, liqRBot, liqH, 32);

        let liquidMesh;
        if (texInfo.tex) {
            const topCol = new THREE.Color(texInfo.topHex);
            const botCol = new THREE.Color(texInfo.botHex);
            if (hasExtraEspresso) topCol.multiplyScalar(0.8);
            if (hasOatmilk) topCol.lerp(new THREE.Color(0xf3e5d0), 0.25);

            const sideMat = new THREE.MeshStandardMaterial({
                map: texInfo.tex,
                roughness: 0.28,
                transparent: false
            });
            const topMat = new THREE.MeshStandardMaterial({ color: topCol, roughness: 0.25 });
            const botMat = new THREE.MeshStandardMaterial({ color: botCol, roughness: 0.3 });
            liquidMesh = new THREE.Mesh(liquidGeom, [sideMat, topMat, botMat]);
        } else {
            const mat = new THREE.MeshStandardMaterial({
                color: liqColor,
                roughness: isSmoothie ? 0.52 : 0.2,
                transparent: !isCreamyOpaque,
                opacity: isCreamyOpaque ? 1.0 : 0.78,
                depthWrite: isCreamyOpaque
            });
            liquidMesh = new THREE.Mesh(liquidGeom, mat);
        }

        liquidMesh.position.y = liqBaseY + liqH / 2;
        liquidMesh.renderOrder = isCreamyOpaque ? 1 : 3;
        modelGroup.add(liquidMesh);

        // Phin cà phê Inox cho Cà Phê Đen Đá Mộc
        if (preset === 'ca-phe-den') {
            const steelMat = new THREE.MeshStandardMaterial({ color: 0xcbd5e1, metalness: 0.82, roughness: 0.22 });
            const phinSaucer = new THREE.Mesh(new THREE.CylinderGeometry(0.9, 0.86, 0.04, 28), steelMat);
            phinSaucer.position.y = glassH + 0.04;
            const phinBody = new THREE.Mesh(new THREE.CylinderGeometry(0.52, 0.44, 0.48, 28), steelMat);
            phinBody.position.y = glassH + 0.29;
            const phinLid = new THREE.Mesh(new THREE.CylinderGeometry(0.55, 0.55, 0.04, 28), steelMat);
            phinLid.position.y = glassH + 0.55;
            const phinKnob = new THREE.Mesh(new THREE.SphereGeometry(0.06, 12, 12), steelMat);
            phinKnob.position.y = glassH + 0.6;
            modelGroup.add(phinSaucer, phinBody, phinLid, phinKnob);
        }

        // Bọt kem cà phê nhô nhẹ cho Bạc Xỉu Cốt Dừa
        if (preset === 'bac-xiu') {
            const foamCap = new THREE.Mesh(
                new THREE.SphereGeometry(liqRTop * 0.9, 24, 14, 0, Math.PI * 2, 0, Math.PI * 0.45),
                new THREE.MeshStandardMaterial({ color: 0xc57f3f, roughness: 0.48 })
            );
            foamCap.scale.set(1, 0.42, 1);
            foamCap.position.y = liquidTopY - 0.03;
            foamCap.renderOrder = 4;
            modelGroup.add(foamCap);
        }

        // Chóp xoáy kem sinh tố cho Sinh tố Bơ / Xoài
        if (isSmoothie) {
            const swirlMat = new THREE.MeshStandardMaterial({ color: liqColor, roughness: 0.45 });
            const cone = new THREE.Mesh(new THREE.ConeGeometry(rTop * 0.48, 0.3, 24), swirlMat);
            cone.position.y = liquidTopY + 0.12;
            const ring1 = new THREE.Mesh(new THREE.TorusGeometry(rTop * 0.4, 0.075, 10, 24), swirlMat);
            ring1.rotation.x = Math.PI / 2;
            ring1.position.y = liquidTopY;
            modelGroup.add(cone, ring1);
        }

        // Hạt sen dưới đáy ly Ô Long Sen Vàng
        if (preset === 'tra-sen') {
            const lotusMat = new THREE.MeshStandardMaterial({ color: 0xfde68a, roughness: 0.4 });
            for (let l = 0; l < 12; l++) {
                const a = l * 1.15;
                const rad = 0.14 + (l % 3) * 0.12;
                const seed = new THREE.Mesh(new THREE.SphereGeometry(0.095, 10, 10), lotusMat);
                seed.scale.set(1.0, 0.82, 1.2);
                seed.position.set(Math.cos(a) * rad, 0.22 + Math.floor(l / 6) * 0.13, Math.sin(a) * rad);
                seed.renderOrder = 2;
                modelGroup.add(seed);
            }
        }

        // Quả vải + cánh hoa hồng cho Trà Vải Hoa Hồng
        if (preset === 'tra-vai') {
            const lycheeMat = new THREE.MeshStandardMaterial({ color: 0xfff8f0, roughness: 0.25 });
            for (let v = 0; v < 3; v++) {
                const a = v * 2.1;
                const lychee = new THREE.Mesh(new THREE.SphereGeometry(0.18, 14, 14), lycheeMat);
                lychee.position.set(Math.cos(a) * 0.22, 0.4 + v * 0.2, Math.sin(a) * 0.22);
                lychee.renderOrder = 2;
                modelGroup.add(lychee);
            }
            const petalMat = new THREE.MeshStandardMaterial({ color: 0xf43f5e, roughness: 0.4, side: THREE.DoubleSide });
            for (let rp = 0; rp < 3; rp++) {
                const petal = new THREE.Mesh(new THREE.CircleGeometry(0.11, 10), petalMat);
                petal.rotation.set(-Math.PI / 2 + 0.2, 0, rp);
                petal.position.set((rp - 1) * 0.16, liquidTopY + 0.04, (rp % 2 - 0.5) * 0.15);
                petal.renderOrder = 7;
                modelGroup.add(petal);
            }
        }

        // Lá trà xanh & hoa nhài cho Lục Trà Hoa Nhài
        if (preset === 'luc-tra') {
            const leafMat = new THREE.MeshStandardMaterial({ color: 0x4d7c0f, roughness: 0.55, side: THREE.DoubleSide });
            for (let lf = 0; lf < 6; lf++) {
                const leaf = new THREE.Mesh(new THREE.BoxGeometry(0.18, 0.02, 0.07), leafMat);
                leaf.position.set((Math.random() - 0.5) * 0.4, 0.24 + lf * 0.04, (Math.random() - 0.5) * 0.4);
                leaf.rotation.set(0.3 * lf, lf, 0.2);
                leaf.renderOrder = 2;
                modelGroup.add(leaf);
            }
            const flowerMat = new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.35 });
            for (let fl = 0; fl < 3; fl++) {
                const flw = new THREE.Mesh(new THREE.DodecahedronGeometry(0.08, 0), flowerMat);
                flw.scale.set(1, 0.45, 1);
                flw.position.set((fl - 1) * 0.2, liquidTopY + 0.03, (fl % 2 - 0.5) * 0.18);
                flw.renderOrder = 7;
                modelGroup.add(flw);
            }
        }

        // Lá bạc hà cho Nước Ép Dưa Hấu Bạc Hà
        if (preset === 'nuoc-ep-dua-hau') {
            const mintMat = new THREE.MeshStandardMaterial({ color: 0x16a34a, roughness: 0.45 });
            for (let m = 0; m < 3; m++) {
                const mint = new THREE.Mesh(new THREE.SphereGeometry(0.1, 8, 8), mintMat);
                mint.scale.set(1.5, 0.25, 0.9);
                mint.position.set(0.12 * (m - 1), liquidTopY + 0.04, 0.06 * m);
                mint.rotation.set(0.25, m * 1.1, 0.2);
                mint.renderOrder = 7;
                modelGroup.add(mint);
            }
        }

        // Lát cam + cây sả cho Cold Brew Cam Sả / Trà Đào Cam Sả
        if (preset === 'cold-brew' || preset === 'tra-dao') {
            addCitrusAndLemongrass(rTop, liquidTopY, true, true);
        }

        // Ống hút
        const showStraw = !isSmoothie && preset !== 'ca-phe-den' && preset !== 'nuoc-ep-cam' && preset !== 'nuoc-ep-dua-hau';
        if (showStraw) {
            const straw = new THREE.Mesh(
                new THREE.CylinderGeometry(0.045, 0.045, glassH + 0.44, 14),
                new THREE.MeshStandardMaterial({ color: 0x3b2314, roughness: 0.5 })
            );
            straw.position.set(0.22, glassH * 0.66, 0.08);
            straw.rotation.z = -0.14;
            straw.renderOrder = 5;
            modelGroup.add(straw);
        }

        // Đá viên 3D nổi rõ trên mặt chất lỏng theo đúng % (0 / 30 / 50 / 70 / 100)
        const skipIce = isSmoothie || preset === 'nuoc-ep-cam' || preset === 'nuoc-ep-dua-hau';
        const iceCount = skipIce ? 0 : Math.round((Math.max(0, Math.min(100, state.icePercent)) / 100) * 10);
        if (iceCount > 0) {
            const iceMat = new THREE.MeshPhysicalMaterial({
                color: 0xf4fbff,
                transparent: true,
                opacity: 0.72,
                roughness: 0.1
            });

            for (let i = 0; i < iceCount; i++) {
                const cube = new THREE.Mesh(new THREE.BoxGeometry(0.23, 0.2, 0.23), iceMat);
                const angle = (i / Math.max(1, iceCount)) * Math.PI * 2 + (i % 2) * 0.4;
                const r = (i % 3 === 0) ? 0.14 : rTop * 0.44;
                const yPos = (liquidTopY - 0.06) - Math.floor(i / 5) * 0.16;
                cube.position.set(Math.cos(angle) * r, yPos, Math.sin(angle) * r);
                cube.rotation.set(i * 0.5, i * 0.8, i * 0.3);
                cube.renderOrder = 6;
                modelGroup.add(cube);
                iceMeshes.push({ mesh: cube, baseY: yPos, phase: i * 0.9 });
            }
        }

        // Topping Trân châu đen / trắng / Thạch (đặt vòng ngoài áp sát thành ly bên trong để thấy rõ cả ở trà sữa đặc!)
        const hasBlackBoba = state.toppings.some(t => t.toLowerCase().includes('trân châu đen')) || preset === 'tra-sua-duong-den';
        const hasWhiteBoba = state.toppings.some(t => t.toLowerCase().includes('trân châu trắng'));
        const hasJelly = state.toppings.some(t => t.toLowerCase().includes('thạch'));

        if (hasBlackBoba || hasWhiteBoba) {
            const outerPearls = 18;
            for (let p = 0; p < outerPearls; p++) {
                const isWhite = hasWhiteBoba && (!hasBlackBoba || p % 2 === 1);
                const pearl = new THREE.Mesh(
                    new THREE.SphereGeometry(0.075, 10, 10),
                    new THREE.MeshStandardMaterial({
                        color: isWhite ? 0xfff8eb : 0x1c0f08,
                        roughness: 0.14
                    })
                );
                const row = Math.floor(p / 9);
                const y = 0.2 + row * 0.14;
                const rAtY = THREE.MathUtils.lerp(liqRBot, liqRTop, (y - liqBaseY) / liqH);
                const rad = isCreamyOpaque ? (rAtY - 0.025) : (0.14 + (p % 4) * 0.095);
                const a = (p % 9) * ((Math.PI * 2) / 9) + row * 0.35;
                pearl.position.set(Math.cos(a) * rad, y, Math.sin(a) * rad);
                pearl.renderOrder = 2;
                modelGroup.add(pearl);
            }
        }

        if (hasJelly) {
            const jellyMat = new THREE.MeshStandardMaterial({ color: 0x3b1e0e, roughness: 0.2 });
            for (let j = 0; j < 10; j++) {
                const jCube = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.1, 0.12), jellyMat);
                const a = j * ((Math.PI * 2) / 10);
                const rad = isCreamyOpaque ? (liqRBot - 0.01) : 0.3;
                jCube.position.set(Math.cos(a) * rad, 0.38 + (j % 2) * 0.12, Math.sin(a) * rad);
                jCube.rotation.set(j, j * 0.4, 0);
                jCube.renderOrder = 2;
                modelGroup.add(jCube);
            }
        }

        // Topping Đào miếng (mặc định có ở Trà Đào Cam Sả hoặc khi chọn Topping Đào)
        const hasPeach = state.toppings.some(t => t.toLowerCase().includes('đào')) || preset === 'tra-dao';
        if (hasPeach) {
            const peachMat = new THREE.MeshStandardMaterial({ color: 0xf59e0b, roughness: 0.35 });
            for (let k = 0; k < 3; k++) {
                const wedge = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.08, 12, 1, false, 0, Math.PI * 0.8), peachMat);
                const a = (k / 3) * Math.PI * 2;
                wedge.position.set(Math.cos(a) * 0.32, liquidTopY - 0.02, Math.sin(a) * 0.32);
                wedge.rotation.set(0.4, a, 0.3);
                wedge.renderOrder = 7;
                modelGroup.add(wedge);
            }
        }

        // Topping Kem phô mai Macchiato
        const hasFoam = state.toppings.some(t => t.toLowerCase().includes('kem') || t.toLowerCase().includes('macchiato')) || preset === 'tra-sen';
        if (hasFoam) {
            const foam = new THREE.Mesh(
                new THREE.CylinderGeometry(rTop - 0.03, rTop - 0.05, 0.24, 32),
                new THREE.MeshStandardMaterial({ color: 0xfffbeb, roughness: 0.48 })
            );
            foam.position.y = liquidTopY + 0.09;
            foam.renderOrder = 8;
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
