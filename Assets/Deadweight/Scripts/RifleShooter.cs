using System.Collections;
using UnityEngine;

public class RifleShooter : MonoBehaviour
{
    [Header("References")]
    public HotbarManager hotbar;
    public AimBehaviourBasic aimBehaviour;
    public Camera aimCamera;

    [Header("Weapon Stats")]
    public float damage = 38f;
    public float perkDamageMultiplier = 1f;
    public float headshotMultiplier = 1.45f;
    public float range = 100f;
    public float fireRate = 0.42f;
    public LayerMask hitMask = ~0;

    [Header("Ammo")]
    public bool useMagazine = true;
    public bool infiniteAmmoOverride = false;
    public int magazineSize = 10;
    public float reloadDuration = 1.45f;

    [Header("FX & Audio (Optional)")]
    public float tracerDuration = 0.05f;
    public Color tracerColor = new Color(1f, 0.85f, 0.45f, 0.9f);
    public AudioSource audioSource;
    public AudioClip fireClip;
    public AudioClip reloadClip;
    public AudioClip emptyClickClip;

    private int currentAmmo;
    private bool isReloading;
    private float nextFireTime;

    public int CurrentAmmo => currentAmmo;
    public int MagazineSize => magazineSize;
    public bool IsReloading => isReloading;

    void Start()
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();
        if (aimBehaviour == null) aimBehaviour = GetComponent<AimBehaviourBasic>();
        if (aimCamera == null) aimCamera = Camera.main;

        currentAmmo = magazineSize;
        UpdateAmmoHUD();
    }

    void OnDisable()
    {
        isReloading = false;
    }

    void Update()
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();
        if (aimBehaviour == null) aimBehaviour = GetComponent<AimBehaviourBasic>();
        if (aimCamera == null) aimCamera = Camera.main;

        if (BlackwaterInputGuard.IsUiBlockingGameplay
            || PlayerWaterSwimming.IsPlayerSwimming
            || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive)) return;

        bool gunUnlocked = BlackwaterLoopManager.Instance == null || BlackwaterLoopManager.Instance.gunUnlocked;
        bool carryingCooler = FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer;
        bool hasRifle = gunUnlocked && !carryingCooler && hotbar != null && hotbar.HasItemTypeEquipped(ItemType.Rifle);
        DeadweightHUD.Instance?.SetAmmoVisible(hasRifle && useMagazine);

        if (!hasRifle) return;

        UpdateAmmoHUD();

        if (useMagazine && !isReloading && Input.GetKeyDown(KeyCode.R) && currentAmmo < magazineSize)
        {
            StartCoroutine(ReloadRoutine());
            return;
        }

        // Player can ONLY shoot while aiming down sights (ADS) — never from the hip, even aboard the boat.
        bool isAiming = aimBehaviour != null && aimBehaviour.IsAiming;

        if (isAiming && Input.GetMouseButtonDown(0) && Time.time >= nextFireTime && !isReloading)
        {
            TryFire();
        }
    }

    private void TryFire()
    {
        if (useMagazine && !infiniteAmmoOverride && currentAmmo <= 0)
        {
            if (audioSource != null && emptyClickClip != null) audioSource.PlayOneShot(emptyClickClip);
            else DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RifleEmptyClick, 0.72f);
            StartCoroutine(ReloadRoutine());
            return;
        }

        nextFireTime = Time.time + fireRate;
        if (useMagazine && !infiniteAmmoOverride)
        {
            currentAmmo--;
            UpdateAmmoHUD();
        }

        if (audioSource != null && fireClip != null)
        {
            audioSource.PlayOneShot(fireClip);
        }
        else
        {
            // Punchy Heavy Magnum Rifle blast (hybrid 2D chest punch + 3D spatialized water echo)
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RifleShot, 0.82f, 0.04f, 0.04f);
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.RifleShot, transform.position + Vector3.up * 1.4f, 0.96f, 0.04f, 0.04f, 65f);
        }

        Camera cam = aimCamera != null ? aimCamera : Camera.main;
        if (cam == null) return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 muzzlePos = GetMuzzlePosition();
        DeadweightVfxManager.Instance?.SpawnRifleMuzzleAndShell(muzzlePos, ray.direction, cam.transform.right);
        Vector3 endPoint = ray.origin + ray.direction * range;

        RaycastHit[] hits = Physics.RaycastAll(ray, range, hitMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        bool hitAnything = false;
        foreach (RaycastHit hit in hits)
        {
            // Ignore the player's own colliders
            if (hit.collider.transform.IsChildOf(transform)) continue;

            // Ignore the boat's own colliders when shooting from aboard the boat (never skip an IDamageable enemy on/beside the boat)
            if (BoatController.ActiveBoat != null
                && BoatController.ActiveBoat.IsPlayerAboard
                && hit.collider.GetComponentInParent<IDamageable>() == null
                && hit.collider.transform.IsChildOf(BoatController.ActiveBoat.transform))
            {
                continue;
            }

            hitAnything = true;
            endPoint = hit.point;
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                // Avoid CompareTag("Head") throwing if the "Head" tag is not defined in TagManager
                bool isHeadshot = hit.collider.tag == "Head"
                                  || hit.collider.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0;
                float effectiveDamage = damage * Mathf.Max(1f, perkDamageMultiplier);
                float finalDamage = isHeadshot ? effectiveDamage * headshotMultiplier : effectiveDamage;
                target.TakeDamage(finalDamage, hit.point, ray.direction);
                DeadweightHUD.Instance?.ShowHitmarker(isHeadshot);
                DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.ImpactEnemy, hit.point, 0.85f);
                DeadweightVfxManager.Instance?.SpawnBulletImpact(hit.point, hit.normal, DeadweightVfxManager.ImpactKind.Enemy);
            }
            else
            {
                bool hitWater = hit.collider.gameObject.layer == LayerMask.NameToLayer("Water")
                             || hit.point.y <= BlackwaterWaterPhysics.BaseWaterY + 0.35f;
                DeadweightAudioManager.Instance?.PlaySfx3D(
                    hitWater ? DeadweightAudioManager.SfxId.ImpactWater : DeadweightAudioManager.SfxId.ImpactRicochet,
                    hit.point, 0.72f);
                DeadweightVfxManager.Instance?.SpawnBulletImpact(
                    hit.point, hit.normal,
                    hitWater ? DeadweightVfxManager.ImpactKind.Water : DeadweightVfxManager.ImpactKind.HardSurface);
            }
            break;
        }

        if (!hitAnything && ray.direction.y < -0.02f)
        {
            float tWater = (BlackwaterWaterPhysics.BaseWaterY - ray.origin.y) / ray.direction.y;
            if (tWater > 0.5f && tWater < range)
            {
                Vector3 waterHit = ray.origin + ray.direction * tWater;
                endPoint = waterHit;
                DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.ImpactWater, waterHit, 0.68f);
                DeadweightVfxManager.Instance?.SpawnBulletImpact(waterHit, Vector3.up, DeadweightVfxManager.ImpactKind.Water);
            }
        }

        StartCoroutine(ShowTracer(muzzlePos, endPoint));
    }

    private IEnumerator ReloadRoutine()
    {
        isReloading = true;
        if (audioSource != null && reloadClip != null)
        {
            audioSource.PlayOneShot(reloadClip);
        }
        else
        {
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RifleReload, 0.80f);
        }

        DeadweightHUD.Instance?.SetAmmoText("RELOADING...");
        yield return new WaitForSeconds(reloadDuration);

        currentAmmo = magazineSize;
        isReloading = false;
        UpdateAmmoHUD();
    }

    private Vector3 GetMuzzlePosition()
    {
        if (hotbar != null && hotbar.CurrentEquippedInstance != null)
        {
            Transform muzzle = hotbar.CurrentEquippedInstance.transform.Find("Muzzle");
            if (muzzle != null) return muzzle.position;
            return hotbar.CurrentEquippedInstance.transform.position + hotbar.CurrentEquippedInstance.transform.forward * 0.45f;
        }

        return transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
    }

    private IEnumerator ShowTracer(Vector3 start, Vector3 end)
    {
        GameObject tracerObj = new GameObject("BulletTracer_Runtime");
        LineRenderer lr = tracerObj.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.startWidth = 0.02f;
        lr.endWidth = 0.008f;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = tracerColor;
        lr.endColor = new Color(tracerColor.r, tracerColor.g, tracerColor.b, 0.1f);
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);

        yield return new WaitForSeconds(tracerDuration);
        Destroy(tracerObj);
    }

    public void ApplyGunUpgrade(int tier)
    {
        switch (tier)
        {
            case 1:
                damage = 52f;
                magazineSize = 15;
                fireRate = 0.32f;
                reloadDuration = 1.15f;
                break;
            case 2:
                damage = 68f;
                magazineSize = 18;
                fireRate = 0.26f;
                reloadDuration = 0.95f;
                break;
            default:
                damage = 38f;
                magazineSize = 10;
                fireRate = 0.42f;
                reloadDuration = 1.45f;
                break;
        }

        currentAmmo = magazineSize;
        isReloading = false;
        UpdateAmmoHUD();
    }

    /// <summary>
    /// Developer Auto-Play bot fire hook: shoots the real rifle directly toward worldTargetPoint
    /// with full audio, bullet tracer, hitmarker, headshot multiplier, and IDamageable damage.
    /// </summary>
    public bool BotTryFireAt(Vector3 worldTargetPoint)
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();

        // Strict weapon lock: never fire while swimming, while carrying the two-handed Fish Cooler, or without the Rifle equipped!
        if (PlayerWaterSwimming.IsPlayerSwimming) return false;
        if (FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer) return false;
        if (hotbar != null && !hotbar.HasItemTypeEquipped(ItemType.Rifle)) return false;

        if (Time.time < nextFireTime || isReloading) return false;

        if (useMagazine && !infiniteAmmoOverride && currentAmmo <= 0)
        {
            if (audioSource != null && emptyClickClip != null) audioSource.PlayOneShot(emptyClickClip);
            else DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RifleEmptyClick, 0.72f);
            StartCoroutine(ReloadRoutine());
            return false;
        }

        nextFireTime = Time.time + fireRate;
        if (useMagazine && !infiniteAmmoOverride)
        {
            currentAmmo--;
            UpdateAmmoHUD();
        }

        if (audioSource != null && fireClip != null)
        {
            audioSource.PlayOneShot(fireClip);
        }
        else
        {
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RifleShot, 0.80f, 0.04f, 0.04f);
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.RifleShot, transform.position + Vector3.up * 1.4f, 0.94f, 0.04f, 0.04f, 65f);
        }

        Vector3 muzzlePos = GetMuzzlePosition();
        Camera cam = aimCamera != null ? aimCamera : Camera.main;
        Vector3 rayOrigin = cam != null ? cam.transform.position : muzzlePos;
        Vector3 dir = (worldTargetPoint - rayOrigin);
        if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
        dir.Normalize();

        DeadweightVfxManager.Instance?.SpawnRifleMuzzleAndShell(muzzlePos, dir, transform.right);

        Ray ray = new Ray(rayOrigin, dir);
        Vector3 endPoint = rayOrigin + dir * range;

        RaycastHit[] hits = Physics.RaycastAll(ray, range, hitMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        bool hitDamageable = false;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (BoatController.ActiveBoat != null
                && BoatController.ActiveBoat.IsPlayerAboard
                && hit.collider.GetComponentInParent<IDamageable>() == null
                && hit.collider.transform.IsChildOf(BoatController.ActiveBoat.transform))
            {
                continue;
            }

            endPoint = hit.point;
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                bool isHeadshot = hit.collider.tag == "Head"
                                  || hit.collider.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0;
                float effectiveDamage = damage * Mathf.Max(1f, perkDamageMultiplier);
                float finalDamage = isHeadshot ? effectiveDamage * headshotMultiplier : effectiveDamage;
                target.TakeDamage(finalDamage, hit.point, dir);
                DeadweightHUD.Instance?.ShowHitmarker(isHeadshot);
                DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.ImpactEnemy, hit.point, 0.85f);
                DeadweightVfxManager.Instance?.SpawnBulletImpact(hit.point, hit.normal, DeadweightVfxManager.ImpactKind.Enemy);
                hitDamageable = true;
            }
            break;
        }

        // If a thin obstacle/rail clipped the camera ray while aiming cleanly from muzzle, retry from muzzle directly
        if (!hitDamageable)
        {
            Vector3 muzzleDir = (worldTargetPoint - muzzlePos);
            if (muzzleDir.sqrMagnitude > 0.0001f)
            {
                muzzleDir.Normalize();
                RaycastHit[] muzzleHits = Physics.RaycastAll(new Ray(muzzlePos, muzzleDir), range, hitMask, QueryTriggerInteraction.Ignore);
                System.Array.Sort(muzzleHits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit mh in muzzleHits)
                {
                    if (mh.collider == null || mh.collider.transform.IsChildOf(transform)) continue;
                    IDamageable target = mh.collider.GetComponentInParent<IDamageable>();
                    if (target != null)
                    {
                        endPoint = mh.point;
                        bool isHeadshot = mh.collider.tag == "Head"
                                          || mh.collider.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0;
                        float effectiveDamage = damage * Mathf.Max(1f, perkDamageMultiplier);
                        float finalDamage = isHeadshot ? effectiveDamage * headshotMultiplier : effectiveDamage;
                        target.TakeDamage(finalDamage, mh.point, muzzleDir);
                        DeadweightHUD.Instance?.ShowHitmarker(isHeadshot);
                        break;
                    }
                }
            }
        }

        StartCoroutine(ShowTracer(muzzlePos, endPoint));
        return true;
    }

    private void UpdateAmmoHUD()
    {
        if (!useMagazine || isReloading) return;
        DeadweightHUD.Instance?.SetAmmoText($"AMMO: {currentAmmo} / {magazineSize}");
    }
}
