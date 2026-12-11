import {
  AmbientLight,
  BoxGeometry,
  BufferGeometry,
  CanvasTexture,
  Color,
  DirectionalLight,
  DoubleSide,
  Float32BufferAttribute,
  InstancedMesh,
  Mesh,
  MeshBasicMaterial,
  MeshStandardMaterial,
  Object3D,
  PerspectiveCamera,
  PlaneGeometry,
  PointLight,
  Raycaster,
  Scene,
  SphereGeometry,
  Sprite,
  SpriteMaterial,
  SRGBColorSpace,
  Texture,
  TextureLoader,
  Vector2,
  Vector3,
  WebGLRenderer,
} from "three";
import {
  normalizeSeatType,
  type SeatStore,
  type SemanticSeatState,
  type SemanticSeatType,
} from "../state/seatStore";
import type { RoomLayoutDto, RoomSeatGeometryDto } from "./roomLayoutTypes";
import {
  computeArcPosition,
  computeOverviewCamera,
  computeSeatPovCamera,
  easeInOutCubic,
  lerp,
  type Vec3,
} from "./viewQuality";

const BASE_FOV_DEG = 48;
const MAX_POV_YAW_RAD = (35 * Math.PI) / 180;
const MAX_POV_PITCH_RAD = (20 * Math.PI) / 180;

function parseCssHexToInt(cssValue: string, fallback: number): number {
  const clean = cssValue.trim();
  if (/^#[0-9a-fA-F]{6}$/.test(clean)) {
    return parseInt(clean.slice(1), 16);
  }
  return fallback;
}

function readSeatColorsFromTokens(): Record<SemanticSeatState, Record<SemanticSeatType, number>> {
  const cs =
    typeof window !== "undefined" ? window.getComputedStyle(document.documentElement) : null;
  const royal = parseCssHexToInt(cs?.getPropertyValue("--cr-royal") ?? "", 0x134bce);
  const green = parseCssHexToInt(cs?.getPropertyValue("--cr-accent-green") ?? "", 0x5bb974);
  const yellow = parseCssHexToInt(cs?.getPropertyValue("--cr-accent-yellow") ?? "", 0xe37400);

  return {
    available: {
      standard: green,
      vip: yellow,
      couple: 0xdadce0,
      accessible: royal,
    },
    selected: {
      standard: royal,
      vip: royal,
      couple: royal,
      accessible: royal,
    },
    held: {
      standard: 0xd97706,
      vip: 0xd97706,
      couple: 0xd97706,
      accessible: 0xd97706,
    },
    sold: {
      standard: 0x3c4043,
      vip: 0x3c4043,
      couple: 0x3c4043,
      accessible: 0x3c4043,
    },
  };
}

let SEAT_COLORS: Record<
  SemanticSeatState,
  Record<SemanticSeatType, number>
> = readSeatColorsFromTokens();

export interface CinemaScene3dOptions {
  container: HTMLElement;
  layout: RoomLayoutDto;
  seatStore: SeatStore;
  skipIntroInitially?: boolean;
  onIntroStateChange?: (playing: boolean) => void;
  onPreviewSeatChange?: (seat: RoomSeatGeometryDto | null) => void;
  onSeatDoubleClick?: (seat: RoomSeatGeometryDto) => void;
  onSeatHover?: (seat: RoomSeatGeometryDto | null, clientX: number, clientY: number) => void;
  onContextLost?: () => void;
}

interface SeatInstanceRef {
  mesh: InstancedMesh;
  index: number;
  seat: RoomSeatGeometryDto;
  semanticType: SemanticSeatType;
}

interface CameraFlight {
  fromPos: Vec3;
  toPos: Vec3;
  fromTarget: Vec3;
  toTarget: Vec3;
  arcLiftM: number;
  startMs: number;
  durationMs: number;
  destMode: "overview" | "pov";
}

function createLowPolySeatGeometry(widthM: number, isVip: boolean): BufferGeometry {
  const depth = isVip ? 0.54 : 0.48;
  const backH = isVip ? 0.72 : 0.62;
  const armW = 0.06;

  const boxes: Array<{ w: number; h: number; d: number; x: number; y: number; z: number }> = [
    { w: widthM - armW * 2, h: 0.12, d: depth, x: 0, y: 0.36, z: 0 },
    { w: widthM * 0.5, h: 0.3, d: depth * 0.55, x: 0, y: 0.15, z: 0.04 },
    { w: widthM - armW * 1.4, h: backH, d: 0.1, x: 0, y: 0.36 + backH / 2, z: depth / 2 - 0.04 },
    { w: armW, h: 0.24, d: depth * 0.85, x: -(widthM - armW) / 2, y: 0.48, z: 0.02 },
    { w: armW, h: 0.24, d: depth * 0.85, x: (widthM - armW) / 2, y: 0.48, z: 0.02 },
  ];

  const positions: number[] = [];
  const normals: number[] = [];
  const indices: number[] = [];
  let vertexOffset = 0;

  for (const b of boxes) {
    const g = new BoxGeometry(b.w, b.h, b.d);
    g.translate(b.x, b.y, b.z);
    const pos = g.attributes.position;
    const norm = g.attributes.normal;
    const idx = g.index;
    for (let i = 0; i < pos.count; i++) {
      positions.push(pos.getX(i), pos.getY(i), pos.getZ(i));
      normals.push(norm.getX(i), norm.getY(i), norm.getZ(i));
    }
    if (idx) {
      for (let i = 0; i < idx.count; i++) {
        indices.push(idx.getX(i) + vertexOffset);
      }
    }
    vertexOffset += pos.count;
    g.dispose();
  }

  const merged = new BufferGeometry();
  merged.setAttribute("position", new Float32BufferAttribute(positions, 3));
  merged.setAttribute("normal", new Float32BufferAttribute(normals, 3));
  merged.setIndex(indices);
  merged.computeBoundingSphere();
  return merged;
}

function createCurvedScreenGeometry(
  widthM: number,
  heightM: number,
  curvature: number
): BufferGeometry {
  if (curvature <= 0.005) {
    return new PlaneGeometry(widthM, heightM, 1, 1);
  }
  const segments = 24;
  const geom = new PlaneGeometry(widthM, heightM, segments, 1);
  const pos = geom.attributes.position;
  const maxCurveZ = widthM * curvature * 0.42;

  for (let i = 0; i < pos.count; i++) {
    const x = pos.getX(i);
    const normX = x / (widthM / 2);
    const zOffset = normX * normX * maxCurveZ;
    pos.setZ(i, zOffset);
  }
  pos.needsUpdate = true;
  geom.computeVertexNormals();
  return geom;
}

function createFallbackScreenTexture(title: string): CanvasTexture {
  const c = document.createElement("canvas");
  c.width = 512;
  c.height = 256;
  const ctx = c.getContext("2d");
  if (ctx) {
    const grad = ctx.createLinearGradient(0, 0, 512, 256);
    grad.addColorStop(0, "#1c2433");
    grad.addColorStop(0.5, "#2b3648");
    grad.addColorStop(1, "#161b26");
    ctx.fillStyle = grad;
    ctx.fillRect(0, 0, 512, 256);

    ctx.fillStyle = "rgba(232, 234, 237, 0.85)";
    ctx.font = "500 26px sans-serif";
    ctx.textAlign = "center";
    ctx.fillText(title, 256, 134);
  }
  const tex = new CanvasTexture(c);
  tex.colorSpace = SRGBColorSpace;
  return tex;
}

function createLabelSprite(
  text: string,
  bg: string,
  fg: string,
  scaleW = 0.48,
  scaleH = 0.28
): Sprite {
  const c = document.createElement("canvas");
  c.width = 128;
  c.height = 64;
  const ctx = c.getContext("2d");
  if (ctx) {
    ctx.fillStyle = bg;
    ctx.fillRect(0, 0, 128, 64);
    ctx.fillStyle = fg;
    ctx.font = "600 34px sans-serif";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(text, 64, 34);
  }
  const tex = new CanvasTexture(c);
  tex.colorSpace = SRGBColorSpace;
  const mat = new SpriteMaterial({ map: tex, transparent: true, depthWrite: false });
  const sprite = new Sprite(mat);
  sprite.scale.set(scaleW, scaleH, 1);
  return sprite;
}

export class CinemaScene3d {
  private readonly container: HTMLElement;
  private readonly layout: RoomLayoutDto;
  private readonly seatStore: SeatStore;
  private readonly options: CinemaScene3dOptions;

  private readonly scene = new Scene();
  private readonly camera: PerspectiveCamera;
  private readonly renderer: WebGLRenderer;
  private readonly raycaster = new Raycaster();
  private readonly pointerNdc = new Vector2();

  private readonly seatInstances = new Map<string, SeatInstanceRef>();
  private readonly instancedMeshes: InstancedMesh[] = [];
  private readonly disposableGeometries: BufferGeometry[] = [];
  private readonly disposableMaterials: Array<{ dispose(): void }> = [];
  private readonly disposableTextures: Texture[] = [];
  private readonly dummy = new Object3D();
  private readonly tempColor = new Color();

  private screenMaterial!: MeshStandardMaterial;
  private screenBounceLight!: PointLight;
  private silhouetteMesh: InstancedMesh | null = null;
  private unsubscribeStore: (() => void) | null = null;

  // Animation & render-on-demand state
  private rafId: number | null = null;
  private disposed = false;
  private paused = false;
  private needsRender = true;
  private introPlaying = false;
  private introStartMs = 0;
  private readonly introDurationMs = 2100;

  // Camera mode: overview vs POV
  private cameraMode: "overview" | "pov" = "overview";
  private previewSeat: RoomSeatGeometryDto | null = null;
  private activeFlight: CameraFlight | null = null;
  private currentLookTarget = new Vector3();

  // Overview orbit state
  private orbitYaw = 0;
  private orbitPitch = 0.34;
  private orbitRadius = 1;
  private overviewTarget = new Vector3();
  private baseOverviewRadius = 1;

  // POV look-around state (clamped yaw +-35 deg, pitch +-20 deg)
  private povBaseYaw = 0;
  private povBasePitch = 0;
  private povOffsetYaw = 0;
  private povOffsetPitch = 0;
  private povFov = BASE_FOV_DEG;

  // Realtime pulse tracking (seatId -> endMs)
  private readonly pulseDeadlines = new Map<string, number>();

  // Pointer interaction state
  private isDragging = false;
  private dragMoved = false;
  private lastPointerX = 0;
  private lastPointerY = 0;
  private hoveredSeatId: string | null = null;
  private lastClickSeatId: string | null = null;
  private lastClickMs = 0;

  constructor(options: CinemaScene3dOptions) {
    this.options = options;
    this.container = options.container;
    this.layout = options.layout;
    this.seatStore = options.seatStore;

    const width = Math.max(300, this.container.clientWidth || 640);
    const height = Math.max(240, this.container.clientHeight || 420);

    this.scene.background = new Color(0x111317);
    this.camera = new PerspectiveCamera(BASE_FOV_DEG, width / height, 0.12, 90);

    this.renderer = new WebGLRenderer({
      antialias: true,
      powerPreference: "high-performance",
      alpha: false,
    });
    const isMobile = window.matchMedia("(max-width: 768px)").matches;
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, isMobile ? 1.5 : 2));
    this.renderer.setSize(width, height);
    this.renderer.outputColorSpace = SRGBColorSpace;
    this.renderer.domElement.setAttribute("aria-hidden", "true");
    this.renderer.domElement.style.display = "block";
    this.renderer.domElement.style.width = "100%";
    this.renderer.domElement.style.height = "100%";
    this.container.appendChild(this.renderer.domElement);

    this.setupLights();
    this.buildRoomShell();
    this.buildScreen();
    this.buildSeats();
    this.buildSilhouettes();
    this.setupOverviewCamera();
    this.bindEvents();

    this.unsubscribeStore = this.seatStore.subscribe((_store, event) => {
      const now = performance.now();
      for (const id of event.changedSeatIds) {
        if (event.reason === "realtime") {
          this.pulseDeadlines.set(id, now + 550);
        }
        this.updateSeatColor(id);
      }
      if (this.cameraMode === "pov") {
        this.updateOcclusionSilhouettes();
      }
      this.requestRender();
    });

    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (!options.skipIntroInitially && !reducedMotion) {
      this.startIntro();
    } else {
      this.applyFinalSeatTransforms();
      this.screenMaterial.emissiveIntensity = 0.92;
      this.screenBounceLight.intensity = 1.6;
      this.applyOverviewOrbitPose();
      this.requestRender();
    }
  }

  private setupLights(): void {
    const ambient = new AmbientLight(0xdbe2f0, 0.55);
    this.scene.add(ambient);

    const keyLight = new DirectionalLight(0xffffff, 0.7);
    keyLight.position.set(0, this.layout.roomHeightM + 2, this.layout.roomDepthM * 0.7);
    this.scene.add(keyLight);

    this.screenBounceLight = new PointLight(0xc2d8ff, 1.4, this.layout.roomDepthM * 1.4, 1.5);
    this.screenBounceLight.position.set(
      0,
      this.layout.screen.bottomElevationM + this.layout.screen.heightM * 0.5,
      1.6
    );
    this.scene.add(this.screenBounceLight);
  }

  private buildRoomShell(): void {
    const { roomWidthM, roomDepthM, roomHeightM, totalRows, rowPitchM, riserHeightM, screen } =
      this.layout;

    const wallMat = new MeshStandardMaterial({ color: 0x1b1e24, roughness: 0.92, metalness: 0.05 });
    const floorMat = new MeshStandardMaterial({
      color: 0x16181d,
      roughness: 0.95,
      metalness: 0.02,
    });
    const riserMat = new MeshStandardMaterial({
      color: 0x20232a,
      roughness: 0.9,
      metalness: 0.04,
    });
    const ledMat = new MeshBasicMaterial({ color: 0xf9ab00 });
    const speakerMat = new MeshStandardMaterial({ color: 0x2a2e36, roughness: 0.7 });
    this.disposableMaterials.push(wallMat, floorMat, riserMat, ledMat, speakerMat);

    const floorGeo = new PlaneGeometry(roomWidthM, roomDepthM);
    this.disposableGeometries.push(floorGeo);
    const floor = new Mesh(floorGeo, floorMat);
    floor.rotation.x = -Math.PI / 2;
    floor.position.set(0, -0.02, roomDepthM / 2 - 0.5);
    this.scene.add(floor);

    const riserGeo = new BoxGeometry(roomWidthM - 0.3, 0.14, rowPitchM);
    const ledGeo = new BoxGeometry(roomWidthM - 1.2, 0.025, 0.03);
    this.disposableGeometries.push(riserGeo, ledGeo);

    for (let r = 0; r < totalRows; r++) {
      const y = r * riserHeightM;
      const z = screen.distanceM + r * rowPitchM;
      const stepMesh = new Mesh(riserGeo, riserMat);
      stepMesh.position.set(0, y - 0.07, z);
      this.scene.add(stepMesh);

      if (r > 0) {
        const led = new Mesh(ledGeo, ledMat);
        led.position.set(0, y - 0.01, z - rowPitchM / 2 + 0.02);
        this.scene.add(led);
      }
    }

    const sideWallGeo = new PlaneGeometry(roomDepthM, roomHeightM);
    const backWallGeo = new PlaneGeometry(roomWidthM, roomHeightM);
    this.disposableGeometries.push(sideWallGeo, backWallGeo);

    const leftWall = new Mesh(sideWallGeo, wallMat);
    leftWall.rotation.y = Math.PI / 2;
    leftWall.position.set(-roomWidthM / 2, roomHeightM / 2, roomDepthM / 2 - 0.5);
    this.scene.add(leftWall);

    const rightWall = new Mesh(sideWallGeo, wallMat);
    rightWall.rotation.y = -Math.PI / 2;
    rightWall.position.set(roomWidthM / 2, roomHeightM / 2, roomDepthM / 2 - 0.5);
    this.scene.add(rightWall);

    const backWall = new Mesh(backWallGeo, wallMat);
    backWall.rotation.y = Math.PI;
    backWall.position.set(0, roomHeightM / 2, roomDepthM - 0.5);
    this.scene.add(backWall);

    const frontWall = new Mesh(backWallGeo, wallMat);
    frontWall.position.set(0, roomHeightM / 2, -0.35);
    this.scene.add(frontWall);

    const speakerGeo = new BoxGeometry(0.28, 0.65, 0.32);
    this.disposableGeometries.push(speakerGeo);
    for (let i = 0; i < 3; i++) {
      const z = screen.distanceM + i * Math.max(2.5, (roomDepthM - screen.distanceM) / 3);
      const y = roomHeightM * 0.55;
      const spL = new Mesh(speakerGeo, speakerMat);
      spL.position.set(-roomWidthM / 2 + 0.16, y, z);
      const spR = new Mesh(speakerGeo, speakerMat);
      spR.position.set(roomWidthM / 2 - 0.16, y, z);
      this.scene.add(spL, spR);
    }

    const exitLeft = createLabelSprite("EXIT", "#1e8e3e", "#ffffff", 0.72, 0.3);
    exitLeft.position.set(-roomWidthM / 2 + 0.9, 2.6, 0.3);
    const exitRight = createLabelSprite("EXIT", "#1e8e3e", "#ffffff", 0.72, 0.3);
    exitRight.position.set(roomWidthM / 2 - 0.9, 2.6, 0.3);
    this.scene.add(exitLeft, exitRight);
    this.disposableMaterials.push(exitLeft.material, exitRight.material);
    if (exitLeft.material.map) this.disposableTextures.push(exitLeft.material.map);
    if (exitRight.material.map) this.disposableTextures.push(exitRight.material.map);
  }

  private buildScreen(): void {
    const { screen, auditoriumName } = this.layout;
    const screenGeo = createCurvedScreenGeometry(screen.widthM, screen.heightM, screen.curvature);
    this.disposableGeometries.push(screenGeo);

    const fallbackTex = createFallbackScreenTexture(auditoriumName);
    this.disposableTextures.push(fallbackTex);

    this.screenMaterial = new MeshStandardMaterial({
      color: 0xffffff,
      map: fallbackTex,
      emissive: new Color(0xffffff),
      emissiveMap: fallbackTex,
      emissiveIntensity: 0.92,
      roughness: 0.4,
      metalness: 0.0,
      side: DoubleSide,
    });
    this.disposableMaterials.push(this.screenMaterial);

    const screenMesh = new Mesh(screenGeo, this.screenMaterial);
    screenMesh.position.set(0, screen.bottomElevationM + screen.heightM / 2, 0);
    this.scene.add(screenMesh);

    const imgUrl = this.layout.movieBackdropUrl || this.layout.moviePosterUrl;
    if (imgUrl) {
      const loader = new TextureLoader();
      loader.setCrossOrigin("anonymous");
      loader.load(
        imgUrl,
        (tex) => {
          if (this.disposed) {
            tex.dispose();
            return;
          }
          tex.colorSpace = SRGBColorSpace;
          this.disposableTextures.push(tex);
          this.screenMaterial.map = tex;
          this.screenMaterial.emissiveMap = tex;
          this.screenMaterial.needsUpdate = true;
          this.requestRender();
        },
        undefined,
        () => {
          // CORS or network failure: keep fallback texture
        }
      );
    }
  }

  private buildSeats(): void {
    const grouped: Record<SemanticSeatType, RoomSeatGeometryDto[]> = {
      standard: [],
      vip: [],
      couple: [],
      accessible: [],
    };

    const rowEdgeX = new Map<string, { minX: number; y: number; z: number }>();

    for (const seat of this.layout.seats) {
      const rawType =
        seat.seatType === 1 || seat.seatType === "Vip"
          ? "Vip"
          : seat.seatType === 2 || seat.seatType === "Couple"
            ? "Couple"
            : "Standard";
      const sType = normalizeSeatType(rawType, seat.isAccessible);
      grouped[sType].push(seat);

      const cur = rowEdgeX.get(seat.rowLabel);
      if (!cur || seat.x < cur.minX) {
        rowEdgeX.set(seat.rowLabel, { minX: seat.x, y: seat.y, z: seat.z });
      }
    }

    const basePitch = this.layout.seatPitchM;
    const typeConfigs: Array<{ type: SemanticSeatType; width: number; vip: boolean }> = [
      { type: "standard", width: basePitch * 0.88, vip: false },
      { type: "vip", width: basePitch * 0.98, vip: true },
      { type: "couple", width: basePitch * 1.45, vip: true },
      { type: "accessible", width: basePitch * 0.92, vip: false },
    ];

    for (const cfg of typeConfigs) {
      const list = grouped[cfg.type];
      if (list.length === 0) continue;

      const geo = createLowPolySeatGeometry(cfg.width, cfg.vip);
      const mat = new MeshStandardMaterial({
        color: 0xffffff,
        roughness: 0.65,
        metalness: 0.08,
      });
      this.disposableGeometries.push(geo);
      this.disposableMaterials.push(mat);

      const mesh = new InstancedMesh(geo, mat, list.length);
      mesh.userData.seatList = list;
      this.instancedMeshes.push(mesh);
      this.scene.add(mesh);

      list.forEach((seat, idx) => {
        this.seatInstances.set(seat.showtimeSeatId, {
          mesh,
          index: idx,
          seat,
          semanticType: cfg.type,
        });
        this.updateSeatColor(seat.showtimeSeatId);
      });
      if (mesh.instanceColor) mesh.instanceColor.needsUpdate = true;
    }

    for (const [label, info] of rowEdgeX.entries()) {
      const sprite = createLabelSprite(label, "rgba(32,33,36,0.75)", "#e8eaed", 0.42, 0.28);
      sprite.position.set(info.minX - 0.72, info.y + 0.45, info.z);
      this.scene.add(sprite);
      this.disposableMaterials.push(sprite.material);
      if (sprite.material.map) this.disposableTextures.push(sprite.material.map);
    }
  }

  /**
   * Minimalist dark head silhouettes rendered ONLY on sold seats in front rows during POV mode
   * so users can realistically judge sightline occlusion.
   */
  private buildSilhouettes(): void {
    const count = Math.max(1, this.layout.seats.length);
    const headGeo = new SphereGeometry(0.115, 10, 8);
    const mat = new MeshStandardMaterial({
      color: 0x0b0c0f,
      roughness: 0.95,
      metalness: 0.0,
    });
    this.disposableGeometries.push(headGeo);
    this.disposableMaterials.push(mat);

    const mesh = new InstancedMesh(headGeo, mat, count);
    mesh.visible = false;
    mesh.count = 0;
    this.silhouetteMesh = mesh;
    this.scene.add(mesh);
  }

  private updateOcclusionSilhouettes(): void {
    if (!this.silhouetteMesh) return;
    if (this.cameraMode !== "pov" || !this.previewSeat) {
      this.silhouetteMesh.visible = false;
      this.silhouetteMesh.count = 0;
      return;
    }

    let idx = 0;
    for (const seat of this.layout.seats) {
      if (seat.rowIndex >= this.previewSeat.rowIndex) continue;
      if (this.seatStore.getVisualState(seat.showtimeSeatId) !== "sold") continue;

      this.dummy.position.set(seat.x, seat.y + this.layout.eyeHeightM + 0.04, seat.z);
      this.dummy.scale.set(1, 1.15, 1);
      this.dummy.rotation.set(0, 0, 0);
      this.dummy.updateMatrix();
      this.silhouetteMesh.setMatrixAt(idx, this.dummy.matrix);
      idx++;
    }

    this.silhouetteMesh.count = idx;
    this.silhouetteMesh.visible = idx > 0;
    this.silhouetteMesh.instanceMatrix.needsUpdate = true;
  }

  private applyFinalSeatTransforms(): void {
    for (const ref of this.seatInstances.values()) {
      this.dummy.position.set(ref.seat.x, ref.seat.y, ref.seat.z);
      this.dummy.scale.set(1, 1, 1);
      this.dummy.rotation.set(0, 0, 0);
      this.dummy.updateMatrix();
      ref.mesh.setMatrixAt(ref.index, this.dummy.matrix);
    }
    for (const mesh of this.instancedMeshes) {
      mesh.instanceMatrix.needsUpdate = true;
      mesh.computeBoundingSphere();
    }
  }

  private updateSeatColor(seatId: string, nowMs = performance.now()): void {
    const ref = this.seatInstances.get(seatId);
    if (!ref) return;
    const state = this.seatStore.getVisualState(seatId);
    const hex = SEAT_COLORS[state][ref.semanticType];
    this.tempColor.setHex(hex);

    const pulseEnd = this.pulseDeadlines.get(seatId);
    if (pulseEnd && nowMs < pulseEnd) {
      const ratio = (pulseEnd - nowMs) / 550;
      const flash = Math.sin(ratio * Math.PI) * 0.35;
      this.tempColor.offsetHSL(0, 0, flash);
    } else if (this.previewSeat?.showtimeSeatId === seatId) {
      this.tempColor.offsetHSL(0, 0, 0.18);
    } else if (this.hoveredSeatId === seatId && state !== "sold") {
      this.tempColor.offsetHSL(0, 0, 0.14);
    }

    ref.mesh.setColorAt(ref.index, this.tempColor);
    if (ref.mesh.instanceColor) {
      ref.mesh.instanceColor.needsUpdate = true;
    }
  }

  private setupOverviewCamera(): void {
    const pose = computeOverviewCamera(this.layout);
    this.overviewTarget.set(pose.target.x, pose.target.y, pose.target.z);
    this.currentLookTarget.copy(this.overviewTarget);
    const offset = new Vector3(
      pose.position.x - pose.target.x,
      pose.position.y - pose.target.y,
      pose.position.z - pose.target.z
    );
    this.baseOverviewRadius = offset.length();
    this.orbitRadius = this.baseOverviewRadius;
    this.orbitYaw = Math.atan2(offset.x, offset.z);
    this.orbitPitch = Math.asin(Math.max(-0.9, Math.min(0.9, offset.y / this.baseOverviewRadius)));
  }

  private getOverviewPosition(): Vec3 {
    const r = this.orbitRadius;
    const cosP = Math.cos(this.orbitPitch);
    const x = this.overviewTarget.x + r * cosP * Math.sin(this.orbitYaw);
    const y = this.overviewTarget.y + r * Math.sin(this.orbitPitch);
    const z = this.overviewTarget.z + r * cosP * Math.cos(this.orbitYaw);

    const maxX = this.layout.roomWidthM / 2 - 0.6;
    const maxZ = this.layout.roomDepthM - 0.7;
    const maxY = this.layout.roomHeightM - 0.5;
    return {
      x: Math.max(-maxX, Math.min(maxX, x)),
      y: Math.max(1.2, Math.min(maxY, y)),
      z: Math.max(1.8, Math.min(maxZ, z)),
    };
  }

  private applyOverviewOrbitPose(): void {
    const pos = this.getOverviewPosition();
    this.camera.position.set(pos.x, pos.y, pos.z);
    this.currentLookTarget.copy(this.overviewTarget);
    this.camera.lookAt(this.overviewTarget);
    if (this.camera.fov !== BASE_FOV_DEG) {
      this.camera.fov = BASE_FOV_DEG;
      this.camera.updateProjectionMatrix();
    }
  }

  private computePovLookTarget(): Vec3 {
    const yaw = this.povBaseYaw + this.povOffsetYaw;
    const pitch = this.povBasePitch + this.povOffsetPitch;
    const dist = 10;
    const cosP = Math.cos(pitch);
    return {
      x: this.camera.position.x + Math.sin(yaw) * cosP * dist,
      y: this.camera.position.y + Math.sin(pitch) * dist,
      z: this.camera.position.z + Math.cos(yaw) * cosP * dist,
    };
  }

  private applyPovLookPose(): void {
    if (!this.previewSeat) return;
    const look = this.computePovLookTarget();
    this.currentLookTarget.set(look.x, look.y, look.z);
    this.camera.lookAt(this.currentLookTarget);
    if (this.camera.fov !== this.povFov) {
      this.camera.fov = this.povFov;
      this.camera.updateProjectionMatrix();
    }
  }

  public flyToSeat(seat: RoomSeatGeometryDto, instant = false): void {
    if (this.introPlaying) this.skipIntro();

    const prevSeat = this.previewSeat;
    const wasPov = this.cameraMode === "pov";
    const sameRow = wasPov && prevSeat !== null && prevSeat.rowIndex === seat.rowIndex;

    this.previewSeat = seat;
    this.seatStore.setPreviewSeat(seat.showtimeSeatId);
    if (prevSeat) this.updateSeatColor(prevSeat.showtimeSeatId);
    this.updateSeatColor(seat.showtimeSeatId);

    const povPose = computeSeatPovCamera(seat, this.layout.screen, this.layout.eyeHeightM);
    const dx = povPose.target.x - povPose.position.x;
    const dy = povPose.target.y - povPose.position.y;
    const dz = povPose.target.z - povPose.position.z;
    const horiz = Math.sqrt(dx * dx + dz * dz);
    this.povBaseYaw = Math.atan2(dx, dz);
    this.povBasePitch = Math.atan2(dy, Math.max(0.1, horiz));
    this.povOffsetYaw = 0;
    this.povOffsetPitch = 0;
    this.povFov = BASE_FOV_DEG;

    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (instant || reducedMotion) {
      this.activeFlight = null;
      this.cameraMode = "pov";
      this.camera.position.set(povPose.position.x, povPose.position.y, povPose.position.z);
      this.applyPovLookPose();
      this.updateOcclusionSilhouettes();
      this.options.onPreviewSeatChange?.(seat);
      this.requestRender();
      return;
    }

    this.cameraMode = "pov";
    this.updateOcclusionSilhouettes();
    this.activeFlight = {
      fromPos: { x: this.camera.position.x, y: this.camera.position.y, z: this.camera.position.z },
      toPos: povPose.position,
      fromTarget: {
        x: this.currentLookTarget.x,
        y: this.currentLookTarget.y,
        z: this.currentLookTarget.z,
      },
      toTarget: povPose.target,
      arcLiftM: sameRow ? 0.22 : wasPov ? 0.65 : 1.35,
      startMs: performance.now(),
      durationMs: sameRow ? 450 : wasPov ? 750 : 1100,
      destMode: "pov",
    };

    this.options.onPreviewSeatChange?.(seat);
    this.requestRender();
  }

  public flyToOverview(instant = false): void {
    if (this.introPlaying) this.skipIntro();

    const prevSeat = this.previewSeat;
    this.previewSeat = null;
    this.seatStore.setPreviewSeat(null);
    if (prevSeat) this.updateSeatColor(prevSeat.showtimeSeatId);
    this.cameraMode = "overview";
    this.updateOcclusionSilhouettes();
    this.options.onPreviewSeatChange?.(null);

    const overviewPos = this.getOverviewPosition();
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (instant || reducedMotion) {
      this.activeFlight = null;
      this.applyOverviewOrbitPose();
      this.requestRender();
      return;
    }

    this.activeFlight = {
      fromPos: { x: this.camera.position.x, y: this.camera.position.y, z: this.camera.position.z },
      toPos: overviewPos,
      fromTarget: {
        x: this.currentLookTarget.x,
        y: this.currentLookTarget.y,
        z: this.currentLookTarget.z,
      },
      toTarget: {
        x: this.overviewTarget.x,
        y: this.overviewTarget.y,
        z: this.overviewTarget.z,
      },
      arcLiftM: 0.9,
      startMs: performance.now(),
      durationMs: 900,
      destMode: "overview",
    };
    this.requestRender();
  }

  public getPreviewSeat(): RoomSeatGeometryDto | null {
    return this.previewSeat;
  }

  private startIntro(): void {
    this.introPlaying = true;
    this.introStartMs = performance.now();
    this.screenMaterial.emissiveIntensity = 0.05;
    this.screenBounceLight.intensity = 0.15;
    this.options.onIntroStateChange?.(true);
    this.requestRender();
  }

  public skipIntro(): void {
    if (!this.introPlaying) return;
    this.introPlaying = false;
    this.applyFinalSeatTransforms();
    this.screenMaterial.emissiveIntensity = 0.92;
    this.screenBounceLight.intensity = 1.6;
    this.applyOverviewOrbitPose();
    this.options.onIntroStateChange?.(false);
    this.requestRender();
  }

  public setPaused(paused: boolean): void {
    this.paused = paused;
    if (!paused) {
      this.handleResize();
      this.requestRender();
    } else if (this.rafId !== null) {
      window.cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
  }

  public getStats(): { triangles: number; drawCalls: number } {
    return {
      triangles: this.renderer.info.render.triangles,
      drawCalls: this.renderer.info.render.calls,
    };
  }

  private requestRender(): void {
    if (this.disposed || this.paused) return;
    this.needsRender = true;
    if (this.rafId === null) {
      this.rafId = window.requestAnimationFrame(this.tick);
    }
  }

  private readonly tick = (nowMs: number): void => {
    this.rafId = null;
    if (this.disposed || this.paused) return;

    let keepLooping = false;

    if (this.introPlaying) {
      const elapsed = nowMs - this.introStartMs;
      const t = Math.min(1, elapsed / this.introDurationMs);
      const totalRows = Math.max(1, this.layout.totalRows);

      for (const ref of this.seatInstances.values()) {
        const rowStart = (ref.seat.rowIndex / totalRows) * 0.36;
        const rowT = easeInOutCubic((t - rowStart) / 0.34);
        this.dummy.position.set(ref.seat.x, ref.seat.y - (1 - rowT) * 0.45, ref.seat.z);
        this.dummy.scale.set(1, Math.max(0.01, rowT), 1);
        this.dummy.rotation.set(0, 0, 0);
        this.dummy.updateMatrix();
        ref.mesh.setMatrixAt(ref.index, this.dummy.matrix);
      }
      for (const mesh of this.instancedMeshes) {
        mesh.instanceMatrix.needsUpdate = true;
      }

      const screenT = easeInOutCubic((t - 0.42) / 0.42);
      this.screenMaterial.emissiveIntensity = lerp(0.06, 0.92, screenT);
      this.screenBounceLight.intensity = lerp(0.15, 1.6, screenT);

      const camT = easeInOutCubic(t);
      const savedYaw = this.orbitYaw;
      const savedPitch = this.orbitPitch;
      this.orbitYaw = lerp(0.42, savedYaw, camT);
      this.orbitPitch = lerp(0.58, savedPitch, camT);
      this.applyOverviewOrbitPose();
      this.orbitYaw = savedYaw;
      this.orbitPitch = savedPitch;

      if (t >= 1) {
        this.introPlaying = false;
        this.applyFinalSeatTransforms();
        this.applyOverviewOrbitPose();
        this.options.onIntroStateChange?.(false);
      } else {
        keepLooping = true;
      }
    }

    if (this.activeFlight) {
      const fl = this.activeFlight;
      const t = Math.min(1, (nowMs - fl.startMs) / fl.durationMs);
      const pos = computeArcPosition(fl.fromPos, fl.toPos, t, fl.arcLiftM);
      const e = easeInOutCubic(t);
      this.camera.position.set(pos.x, pos.y, pos.z);
      this.currentLookTarget.set(
        lerp(fl.fromTarget.x, fl.toTarget.x, e),
        lerp(fl.fromTarget.y, fl.toTarget.y, e),
        lerp(fl.fromTarget.z, fl.toTarget.z, e)
      );
      this.camera.lookAt(this.currentLookTarget);
      if (this.camera.fov !== BASE_FOV_DEG) {
        this.camera.fov = lerp(this.camera.fov, BASE_FOV_DEG, e);
        this.camera.updateProjectionMatrix();
      }

      if (t >= 1) {
        this.activeFlight = null;
        if (fl.destMode === "overview") {
          this.applyOverviewOrbitPose();
        } else {
          this.applyPovLookPose();
        }
      } else {
        keepLooping = true;
      }
    }

    // Active realtime pulses
    if (this.pulseDeadlines.size > 0) {
      for (const [id, endMs] of this.pulseDeadlines.entries()) {
        this.updateSeatColor(id, nowMs);
        if (nowMs >= endMs) {
          this.pulseDeadlines.delete(id);
        } else {
          keepLooping = true;
        }
      }
    }

    if (this.needsRender || keepLooping) {
      this.needsRender = false;
      this.renderer.render(this.scene, this.camera);
    }

    if (keepLooping) {
      this.rafId = window.requestAnimationFrame(this.tick);
    }
  };

  private pickSeatAt(clientX: number, clientY: number): RoomSeatGeometryDto | null {
    const rect = this.renderer.domElement.getBoundingClientRect();
    if (rect.width === 0 || rect.height === 0) return null;
    this.pointerNdc.x = ((clientX - rect.left) / rect.width) * 2 - 1;
    this.pointerNdc.y = -((clientY - rect.top) / rect.height) * 2 + 1;

    this.raycaster.setFromCamera(this.pointerNdc, this.camera);
    const hits = this.raycaster.intersectObjects(this.instancedMeshes, false);
    if (hits.length === 0) return null;

    const first = hits[0];
    if (first.instanceId === undefined) return null;
    const list = (first.object as InstancedMesh).userData.seatList as
      RoomSeatGeometryDto[] | undefined;
    return list?.[first.instanceId] ?? null;
  }

  private readonly handleResize = (): void => {
    if (this.disposed) return;
    const w = Math.max(300, this.container.clientWidth || 640);
    const h = Math.max(240, this.container.clientHeight || 420);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(w, h);
    this.requestRender();
  };

  private readonly handleVisibility = (): void => {
    this.setPaused(document.hidden);
  };

  private readonly handleContextLost = (ev: Event): void => {
    ev.preventDefault();
    this.setPaused(true);
    this.options.onContextLost?.();
  };

  private readonly handlePointerDown = (ev: PointerEvent): void => {
    if (this.introPlaying) this.skipIntro();
    this.isDragging = true;
    this.dragMoved = false;
    this.lastPointerX = ev.clientX;
    this.lastPointerY = ev.clientY;
  };

  private readonly handlePointerMove = (ev: PointerEvent): void => {
    if (this.isDragging) {
      const dx = ev.clientX - this.lastPointerX;
      const dy = ev.clientY - this.lastPointerY;
      if (Math.abs(dx) > 3 || Math.abs(dy) > 3) {
        this.dragMoved = true;
      }
      this.lastPointerX = ev.clientX;
      this.lastPointerY = ev.clientY;

      if (this.cameraMode === "pov" && !this.activeFlight) {
        this.povOffsetYaw = Math.max(
          -MAX_POV_YAW_RAD,
          Math.min(MAX_POV_YAW_RAD, this.povOffsetYaw + dx * 0.0038)
        );
        this.povOffsetPitch = Math.max(
          -MAX_POV_PITCH_RAD,
          Math.min(MAX_POV_PITCH_RAD, this.povOffsetPitch - dy * 0.0032)
        );
        this.applyPovLookPose();
        this.requestRender();
      } else if (this.cameraMode === "overview" && !this.activeFlight) {
        this.orbitYaw = Math.max(-0.62, Math.min(0.62, this.orbitYaw - dx * 0.0045));
        this.orbitPitch = Math.max(0.12, Math.min(0.68, this.orbitPitch + dy * 0.0035));
        this.applyOverviewOrbitPose();
        this.requestRender();
      }
      return;
    }

    if (this.introPlaying || this.activeFlight) return;
    if (this.cameraMode === "pov") {
      this.options.onSeatHover?.(null, ev.clientX, ev.clientY);
      this.renderer.domElement.style.cursor = "grab";
      return;
    }

    const seat = this.pickSeatAt(ev.clientX, ev.clientY);
    const nextHoverId = seat?.showtimeSeatId ?? null;
    if (nextHoverId !== this.hoveredSeatId) {
      const prev = this.hoveredSeatId;
      this.hoveredSeatId = nextHoverId;
      if (prev) this.updateSeatColor(prev);
      if (nextHoverId) this.updateSeatColor(nextHoverId);
      this.renderer.domElement.style.cursor = seat ? "pointer" : "grab";
      this.requestRender();
    }
    this.options.onSeatHover?.(seat, ev.clientX, ev.clientY);
  };

  private readonly handlePointerUp = (ev: PointerEvent): void => {
    if (!this.isDragging) return;
    this.isDragging = false;
    if (!this.dragMoved) {
      const seat = this.pickSeatAt(ev.clientX, ev.clientY);
      if (seat) {
        const now = performance.now();
        if (this.lastClickSeatId === seat.showtimeSeatId && now - this.lastClickMs < 350) {
          this.options.onSeatDoubleClick?.(seat);
        } else {
          this.flyToSeat(seat);
        }
        this.lastClickSeatId = seat.showtimeSeatId;
        this.lastClickMs = now;
      }
    }
  };

  private readonly handleWheel = (ev: WheelEvent): void => {
    ev.preventDefault();
    if (this.introPlaying) this.skipIntro();
    if (this.cameraMode === "pov") {
      // Very subtle FOV zoom in POV mode
      this.povFov = Math.max(42, Math.min(54, this.povFov + ev.deltaY * 0.01));
      this.applyPovLookPose();
      this.requestRender();
      return;
    }

    this.orbitRadius = Math.max(
      this.baseOverviewRadius * 0.65,
      Math.min(this.baseOverviewRadius * 1.15, this.orbitRadius + ev.deltaY * 0.006)
    );
    this.applyOverviewOrbitPose();
    this.requestRender();
  };

  private readonly handleThemeChanged = (): void => {
    SEAT_COLORS = readSeatColorsFromTokens();
    const nowMs = performance.now();
    for (const seatId of this.seatInstances.keys()) {
      this.updateSeatColor(seatId, nowMs);
    }
    this.requestRender();
  };

  private bindEvents(): void {
    const dom = this.renderer.domElement;
    dom.addEventListener("pointerdown", this.handlePointerDown);
    window.addEventListener("pointermove", this.handlePointerMove);
    window.addEventListener("pointerup", this.handlePointerUp);
    dom.addEventListener("wheel", this.handleWheel, { passive: false });
    dom.addEventListener("webglcontextlost", this.handleContextLost);
    window.addEventListener("resize", this.handleResize);
    window.addEventListener("cinerush:theme-changed", this.handleThemeChanged);
    document.addEventListener("visibilitychange", this.handleVisibility);
  }

  public dispose(): void {
    if (this.disposed) return;
    this.disposed = true;
    if (this.rafId !== null) {
      window.cancelAnimationFrame(this.rafId);
      this.rafId = null;
    }
    this.unsubscribeStore?.();
    const dom = this.renderer.domElement;
    dom.removeEventListener("pointerdown", this.handlePointerDown);
    window.removeEventListener("pointermove", this.handlePointerMove);
    window.removeEventListener("pointerup", this.handlePointerUp);
    dom.removeEventListener("wheel", this.handleWheel);
    dom.removeEventListener("webglcontextlost", this.handleContextLost);
    window.removeEventListener("resize", this.handleResize);
    window.removeEventListener("cinerush:theme-changed", this.handleThemeChanged);
    document.removeEventListener("visibilitychange", this.handleVisibility);

    for (const g of this.disposableGeometries) g.dispose();
    for (const m of this.disposableMaterials) m.dispose();
    for (const t of this.disposableTextures) t.dispose();
    this.renderer.dispose();
    dom.remove();
  }
}
