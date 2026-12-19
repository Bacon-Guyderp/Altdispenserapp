// Minimal stand-ins for the Unity / VRChat / TMP / UdonSharp APIs, only so mcs can type-check.
using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public enum HideFlags { None, HideInHierarchy, DontSave }

    public struct Color32 { public byte r,g,b,a; public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} public static implicit operator Color(Color32 c)=>default; }
    public struct Bounds { public Bounds(Vector3 c,Vector3 s){center=size=min=max=extents=c;} public Vector3 center,size,min,max,extents; public void Encapsulate(Vector3 p){} }
    public struct Matrix4x4 { public static Matrix4x4 identity; public static Matrix4x4 TRS(Vector3 p,Quaternion q,Vector3 s)=>identity; public Vector3 MultiplyPoint3x4(Vector3 v)=>v; public Vector3 MultiplyPoint(Vector3 v)=>v; }
    public static class Random { public static float value=>0; public static float Range(float a,float b)=>0; public static int Range(int a,int b)=>0; public static void InitState(int s){} public static Vector2 insideUnitCircle=>default; }
    public static class Time { public static float time, deltaTime, realtimeSinceStartup, timeSinceLevelLoad; public static int frameCount; }
    public static class Debug { public static void Log(object o){} public static void LogWarning(object o){} public static void LogError(object o){} }
    public static class Application { public static string dataPath; public static bool isPlaying; }
    public static class Physics { public static bool Raycast(Vector3 o,Vector3 d,out RaycastHit h,float m){h=default;return false;} public static bool Raycast(Vector3 o,Vector3 d,out RaycastHit h,float m,int mask){h=default;return false;} public static void IgnoreLayerCollision(int a,int b,bool c){} }
    public struct RaycastHit { public Vector3 point,normal; public float distance; public Collider collider; }
    public static class LayerMask { public static int NameToLayer(string s)=>0; public static string LayerToName(int l)=>""; public static int GetMask(params string[] s)=>0; }
    public enum PrimitiveType { Sphere, Capsule, Cylinder, Cube, Plane, Quad }
    public enum TextAnchor { UpperLeft, MiddleCenter }
    public enum FogMode { Linear, Exponential, ExponentialSquared }
    public enum CameraClearFlags { Skybox, SolidColor, Depth, Nothing }
    public enum RigidbodyInterpolation { None, Interpolate, Extrapolate }
    public enum CollisionDetectionMode { Discrete, Continuous, ContinuousDynamic, ContinuousSpeculative }
    public enum ForceMode { Force, Impulse, VelocityChange, Acceleration }
    public enum LightType { Spot, Directional, Point, Area }
    public enum LightShadows { None, Hard, Soft }
    public enum ShadowCastingMode { Off, On }
    public class Behaviour : Component { public bool enabled; }
    public class MonoBehaviour : Behaviour { }
    public enum MeshTopology { Triangles, Lines }
    public class Material : Object { public Material(Shader s){} public Material(Material m){} public Shader shader; public Color color; public int renderQueue; public Texture mainTexture; public void SetFloat(string n,float f){} public void SetColor(string n,Color c){} public void SetVector(string n,Vector4 v){} public void SetTexture(string n,Texture t){} public bool HasProperty(string n)=>true; public float GetFloat(string n)=>0; public void EnableKeyword(string k){} public void DisableKeyword(string k){} public bool enableInstancing; public Color GetColor(string n)=>default; public void SetInt(string n,int i){} public void SetTextureScale(string n,Vector2 v){} public static implicit operator bool(Material m) => m!=null; public void CopyPropertiesFromMaterial(Material m){} }
    public class Shader : Object { public static Shader Find(string n)=>null; }
    public class Texture : Object { public int width, height; public FilterMode filterMode; public TextureWrapMode wrapMode; }
    public class Texture2D : Texture { public Texture2D(int w,int h){} public Texture2D(int w,int h,TextureFormat f,bool m){} public void SetPixels(Color[] c){} public void SetPixel(int x,int y,Color c){} public void Apply(){} public void Apply(bool a,bool b){} public bool LoadImage(byte[] b)=>true; public byte[] EncodeToPNG()=>null; }
    public enum TextureFormat { RGBA32, RGB24, ARGB32 }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp }
    public class Renderer : Component { public Material sharedMaterial, material; public Material[] sharedMaterials; public UnityEngine.Rendering.ShadowCastingMode shadowCastingMode; public bool receiveShadows; public Bounds bounds; public UnityEngine.Rendering.LightProbeUsage lightProbeUsage; public UnityEngine.Rendering.ReflectionProbeUsage reflectionProbeUsage; }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component { public Mesh sharedMesh, mesh; }
    public class Collider : Component { public bool isTrigger, enabled; public Bounds bounds; public PhysicMaterial sharedMaterial, material; }
    public class PhysicMaterial : Object { public float bounciness, dynamicFriction, staticFriction; }
    public class BoxCollider : Collider { public Vector3 size, center; }
    public class SphereCollider : Collider { public float radius; public Vector3 center; }
    public class CapsuleCollider : Collider { public float radius, height; public int direction; public Vector3 center; }
    public class MeshCollider : Collider { public Mesh sharedMesh; public bool convex; }
    public class Rigidbody : Component { public float mass, drag, angularDrag; public bool useGravity, isKinematic; public Vector3 velocity, angularVelocity; public RigidbodyInterpolation interpolation; public CollisionDetectionMode collisionDetectionMode; public void AddForce(Vector3 f, ForceMode m=ForceMode.Force){} public void Sleep(){} public void WakeUp(){} public Vector3 position; public void MovePosition(Vector3 p){} public void MoveRotation(Quaternion q){} }
    public class Camera : Behaviour { public float nearClipPlane, farClipPlane, fieldOfView; public CameraClearFlags clearFlags; public Color backgroundColor; }
    public class Light : Behaviour { public int cullingMask; public LightType type; public Color color; public float intensity, range, spotAngle; public LightShadows shadows; }
    public class AudioSource : Behaviour { public void Play(){} public void Stop(){} public AudioClip clip; public bool loop, playOnAwake; public float volume, spatialBlend; }
    public class AudioClip : Object {}
    public class ReflectionProbe : Behaviour { public UnityEngine.Rendering.ReflectionProbeMode mode; public Vector3 size; public bool boxProjection; }
    public static class RenderSettings { public static Material skybox; public static bool fog; public static Color fogColor, ambientLight, ambientSkyColor, ambientEquatorColor, ambientGroundColor; public static float fogDensity, fogStartDistance, fogEndDistance, ambientIntensity; public static FogMode fogMode; public static UnityEngine.Rendering.AmbientMode ambientMode; public static Light sun; }
    public static class Resources { public static T Load<T>(string p) where T:Object=>null; public static Object Load(string p)=>null; }
    public class ScriptableObject : Object { public static T CreateInstance<T>() where T:ScriptableObject=>null; public static ScriptableObject CreateInstance(Type t)=>null; }
    public class TextAsset : Object { public string text; }
    public class SerializeField : Attribute {}
    public class HeaderAttribute : Attribute { public HeaderAttribute(string s){} }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string s){} }
    public class RangeAttribute : Attribute { public RangeAttribute(float a,float b){} }
    public class TextAreaAttribute : Attribute { public TextAreaAttribute(){} public TextAreaAttribute(int a,int b){} }
    public class SpaceAttribute : Attribute { public SpaceAttribute(){} public SpaceAttribute(float f){} }
    public class HideInInspector : Attribute {}
    public class RequireComponent : Attribute { public RequireComponent(Type t){} }
    public class AddComponentMenu : Attribute { public AddComponentMenu(string s){} }
    public class DisallowMultipleComponent : Attribute {}
    public class ExecuteInEditMode : Attribute {}
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o){} }
}
namespace UnityEngine.Rendering { public enum ReflectionProbeMode { Baked, Realtime, Custom } public enum IndexFormat { UInt16, UInt32 } public enum AmbientMode { Skybox, Trilight, Flat } public enum ShadowCastingMode { Off, On } public enum CompareFunction { Always } public enum LightProbeUsage { Off, BlendProbes } public enum ReflectionProbeUsage { Off, BlendProbes } }
namespace UnityEngine.SceneManagement { public struct Scene { public string path, name; public bool IsValid()=>true; public bool isDirty; public GameObject[] GetRootGameObjects()=>null; } public static class SceneManager { public static Scene GetActiveScene()=>default; } }
namespace UnityEditor
{
    using UnityEngine;
    public class MenuItem : Attribute { public int priority; public MenuItem(string s){} public MenuItem(string s,bool v){} public MenuItem(string s,bool v,int p){} }
    public class InitializeOnLoad : Attribute {}
    public class InitializeOnLoadMethod : Attribute {}
    public class CustomEditor : Attribute { public CustomEditor(Type t){} }
    public static class AssetDatabase { public static T LoadAssetAtPath<T>(string p) where T:Object=>null; public static Object LoadAssetAtPath(string p,Type t)=>null; public static void CreateAsset(Object o,string p){} public static void SaveAssets(){} public static void Refresh(){} public static bool IsValidFolder(string p)=>true; public static string CreateFolder(string a,string b)=>""; public static bool DeleteAsset(string p)=>true; public static string GetAssetPath(Object o)=>""; public static string[] FindAssets(string f)=>null; public static string[] FindAssets(string f,string[] d)=>null; public static string GUIDToAssetPath(string g)=>""; public static void ImportAsset(string p){} public static void ImportAsset(string p, ImportAssetOptions o){} public static void ImportPackage(string p,bool i){} public static void AddObjectToAsset(Object o,Object a){} public static Object[] LoadAllAssetsAtPath(string p)=>null; public static void StartAssetEditing(){} public static void StopAssetEditing(){} public static string AssetPathToGUID(string p)=>""; public static bool Contains(Object o)=>false; public static void SetLabels(Object o,string[] l){} public static void ForceReserializeAssets(){} public static void SaveAssetIfDirty(Object o){} public static event Action<string> importPackageCompleted; }
    public enum ImportAssetOptions { Default, ForceUpdate, ForceSynchronousImport }
    public static class EditorUtility { public static void DisplayDialog(string a,string b,string c){} public static bool DisplayDialog(string a,string b,string c,string d)=>true; public static void SetDirty(Object o){} public static void DisplayProgressBar(string a,string b,float c){} public static void ClearProgressBar(){} public static bool DisplayCancelableProgressBar(string a,string b,float c)=>false; public static int DisplayDialogComplex(string a,string b,string c,string d,string e)=>0; public static void CopySerialized(Object a,Object b){} }
    public static class EditorApplication { public delegate void CallbackFunction(); public static CallbackFunction update, delayCall; public static bool isCompiling, isUpdating, isPlaying, isPlayingOrWillChangePlaymode; public static double timeSinceStartup; public static void ExecuteMenuItem(string s){} public static event Action projectChanged; }
    public static class EditorGUIUtility { public static void PingObject(Object o){} }
    public static class Selection { public static Object activeObject; public static GameObject activeGameObject; }
    public static class GameObjectUtility { public static void SetStaticEditorFlags(GameObject g, StaticEditorFlags f){} }
    [Flags] public enum StaticEditorFlags { ContributeGI=1, OccluderStatic=2, BatchingStatic=4, OccludeeStatic=16, ReflectionProbeStatic=64, NavigationStatic=8 }
    public class SerializedObject { public SerializedObject(Object o){} public SerializedProperty FindProperty(string n)=>null; public bool ApplyModifiedProperties()=>true; public void ApplyModifiedPropertiesWithoutUndo(){} public void Update(){} }
    public class SerializedProperty { public int intValue, arraySize; public float floatValue; public bool boolValue; public string stringValue; public Object objectReferenceValue; public Color colorValue; public Vector3 vector3Value; public SerializedProperty GetArrayElementAtIndex(int i)=>null; }
    public static class PrefabUtility { }
    public static class Undo { public static void RegisterCreatedObjectUndo(Object o,string s){} public static void DestroyObjectImmediate(Object o){} }
    public static class SessionState { public static bool GetBool(string k,bool d)=>d; public static void SetBool(string k,bool v){} public static int GetInt(string k,int d)=>d; public static void SetInt(string k,int v){} }
    public static class EditorPrefs { public static bool GetBool(string k,bool d=false)=>d; public static void SetBool(string k,bool v){} public static void DeleteKey(string k){} public static int GetInt(string k,int d=0)=>d; public static void SetInt(string k,int v){} }
    public class Editor : ScriptableObject {}
    public class EditorWindow : ScriptableObject {}
    public static class Lightmapping { public static bool BakeAsync()=>true; }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes; }
    public class EditorBuildSettingsScene { public EditorBuildSettingsScene(string p,bool e){} public string path; }
    public static class MonoScriptExt {}
    public class MonoScript : TextAsset { public Type GetClass()=>null; public static MonoScript FromMonoBehaviour(MonoBehaviour m)=>null; }
    public static class PlayerSettings { public static string productName; }
    public enum PackageSource { Unknown }
    public enum BuildTarget { StandaloneWindows64, Android }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget; }
}
namespace UnityEditor.SceneManagement
{
    using UnityEngine.SceneManagement;
    public enum NewSceneSetup { EmptyScene, DefaultGameObjects }
    public enum NewSceneMode { Single, Additive }
    public enum OpenSceneMode { Single, Additive }
    public static class EditorSceneManager { public static Scene NewScene(NewSceneSetup s, NewSceneMode m=NewSceneMode.Single)=>default; public static Scene OpenScene(string p, OpenSceneMode m=OpenSceneMode.Single)=>default; public static bool SaveScene(Scene s)=>true; public static bool SaveScene(Scene s,string p)=>true; public static bool MarkSceneDirty(Scene s)=>true; public static Scene GetActiveScene()=>default; public static bool SaveCurrentModifiedScenesIfUserWantsTo()=>true; public static void MarkAllScenesDirty(){} }
}
namespace TMPro
{
    using UnityEngine;
    public enum TextAlignmentOptions { Center, TopLeft, Left, Top, Midline, MidlineLeft, BottomLeft, Bottom, Right, TopRight, CenterGeoAligned, Justified, Baseline }
    public enum TextOverflowModes { Overflow, Ellipsis, Truncate, Masking, Page }
    public enum FontStyles { Normal=0, Bold=1, Italic=2 }
    public class TMP_FontAsset : Object { public Material material; }
    public class TMP_Settings : Object { public static TMP_FontAsset defaultFontAsset; }
    public class TMP_Text : MonoBehaviour { public string text; public TMP_FontAsset font; public Material fontSharedMaterial, fontMaterial; public float fontSize, fontSizeMin, fontSizeMax, lineSpacing, characterSpacing; public bool enableAutoSizing, enableWordWrapping, richText, isOrthographic, raycastTarget; public TextAlignmentOptions alignment; public TextOverflowModes overflowMode; public Color color; public FontStyles fontStyle; public RectTransform rectTransform; public Vector4 margin; public void ForceMeshUpdate(){} public bool enableCulling; public TextWrappingModes textWrappingMode; }
    public enum TextWrappingModes { NoWrap, Normal }
    public class TextMeshPro : TMP_Text { }
    public class TextMeshProUGUI : TMP_Text { }
}
namespace UnityEngine { public class RectTransform : Transform { public Vector2 sizeDelta, pivot, anchoredPosition, anchorMin, anchorMax; } }
namespace VRC.SDKBase
{
    using UnityEngine;
    public class VRCPlayerApi { public bool isLocal, isMaster; public string displayName; public int playerId; public static VRCPlayerApi GetPlayerById(int id)=>null; public static int GetPlayerCount()=>0; public Vector3 GetPosition()=>default; public Quaternion GetRotation()=>default; public Vector3 GetVelocity()=>default; public void SetVelocity(Vector3 v){} public void TeleportTo(Vector3 p,Quaternion r){} public void TeleportTo(Vector3 p,Quaternion r,VRC_SceneDescriptor.SpawnOrientation o,bool l){}
        public void SetWalkSpeed(float s=2){} public void SetRunSpeed(float s=4){} public void SetStrafeSpeed(float s=2){} public void SetJumpImpulse(float s=3){} public void SetGravityStrength(float s=1){} public float GetWalkSpeed()=>0; public float GetRunSpeed()=>0; public float GetStrafeSpeed()=>0; public float GetJumpImpulse()=>0; public float GetGravityStrength()=>0;
        public bool IsPlayerGrounded()=>true; public bool IsUserInVR()=>false; public bool IsOwner(GameObject g)=>true; public TrackingData GetTrackingData(TrackingDataType t)=>default; public Vector3 GetBonePosition(HumanBodyBones b)=>default; public static bool IsValid(VRCPlayerApi p)=>true; public bool IsValid()=>true; public void PlayHapticEventInHand(VRC_Pickup.PickupHand h,float a,float b,float c){} public void Immobilize(bool b){} public void UseLegacyLocomotion(){} public bool isInstanceOwner; }
    public enum HumanBodyBones { Head }
    public struct TrackingData { public Vector3 position; public Quaternion rotation; }
    public enum TrackingDataType { Head, LeftHand, RightHand, Origin }
    public static class Networking { public static VRCPlayerApi LocalPlayer; public static void SetOwner(VRCPlayerApi p,GameObject g){} public static VRCPlayerApi GetOwner(GameObject g)=>null; public static bool IsOwner(GameObject g)=>true; public static bool IsOwner(VRCPlayerApi p, GameObject g)=>true; public static double GetServerTimeInSeconds()=>0; public static int GetServerTimeInMilliseconds()=>0; public static bool IsMaster; public static bool IsClogged; public static double SimulationTime(GameObject g)=>0; public static bool IsNetworkSettled; }
    public class VRC_Pickup : MonoBehaviour { public enum PickupHand { None, Left, Right } public enum AutoHoldMode { AutoDetect, Yes, No } public enum PickupOrientation { Any, Grip, Gun } }
    public class VRC_SceneDescriptor : MonoBehaviour { public enum SpawnOrientation { Default, AlignPlayerWithSpawnPoint, AlignRoomWithSpawnPoint } public enum SpawnOrder { First, Sequential, Random, Demo } public Transform[] spawns; public SpawnOrder spawnOrder; public SpawnOrientation spawnOrientation; public GameObject ReferenceCamera; public float RespawnHeightY; public bool ForbidUserPortals; public int ObjectBehaviourAtRespawn; }
    public class VRC_Station : MonoBehaviour { public enum Mobility { Mobile, Immobilize, ImmobilizeForVehicle } public void UseStation(VRCPlayerApi p){} public void ExitStation(VRCPlayerApi p){} }
    public class VRC_Interactable : MonoBehaviour {}
    public interface IUdonEventReceiver {}
    public enum NetworkEventTarget { All, Owner, Self }
    public class VRCUrl { public VRCUrl(string s){} }
}
namespace VRC.SDK3.Components
{
    using UnityEngine; using VRC.SDKBase;
    public class VRCSceneDescriptor : VRC_SceneDescriptor { }
    public class VRCPickup : VRC_Pickup { public AutoHoldMode AutoHold; public PickupOrientation orientation; public string InteractionText, UseText; public bool pickupable, DisallowTheft, allowManipulationWhenEquipped; public float ThrowVelocityBoostMinSpeed, ThrowVelocityBoostScale, proximity; public Transform ExactGrip, ExactGun; public VRCPlayerApi currentPlayer; public bool IsHeld; public void Drop(){} }
    public class VRCObjectSync : MonoBehaviour { public void Respawn(){} public void FlagDiscontinuity(){} public bool AllowCollisionOwnershipTransfer; public void SetKinematic(bool b){} public void SetGravity(bool b){} public void TeleportTo(Transform t){} }
    public class VRCStation : VRC_Station { public Mobility PlayerMobility; public bool canUseStationFromStation, disableStationExit, seated; public Transform stationEnterPlayerLocation, stationExitPlayerLocation; public RuntimeAnimatorControllerStub animatorController; }
    public class RuntimeAnimatorControllerStub : Object {}
    public class VRCMirrorReflection : MonoBehaviour {}
}
namespace VRC.SDK3.Persistence
{
    using VRC.SDKBase;
    public static class PlayerData { public static void SetInt(string k,int v){} public static bool TryGetInt(VRCPlayerApi p,string k,out int v){v=0;return false;} public static int GetInt(VRCPlayerApi p,string k)=>0; public static bool HasKey(VRCPlayerApi p,string k)=>false; public static void SetString(string k,string v){} public static bool TryGetString(VRCPlayerApi p,string k,out string v){v=null;return false;} }
}
namespace VRC.Udon { public class UdonBehaviour : UnityEngine.MonoBehaviour { public void SendCustomEvent(string e){} public Common.Interfaces.AbstractUdonProgramSource programSource; public object GetProgramVariable(string n)=>null; public void SetProgramVariable(string n,object v){} public string InteractionText, interactText; public float proximity; public int SyncMethod; } }
namespace VRC.Udon.Common.Interfaces { public abstract class AbstractUdonProgramSource : UnityEngine.ScriptableObject {} public enum NetworkEventTarget { All, Owner, Self } }
namespace VRC.Udon.Common { public struct SerializationResult { public bool success; public int byteCount; } }
namespace UdonSharp
{
    using UnityEngine; using VRC.SDKBase;
    public enum BehaviourSyncMode { Any, None, Continuous, Manual, NoVariableSync }
    public class UdonBehaviourSyncMode : System.Attribute { public UdonBehaviourSyncMode(BehaviourSyncMode m){} }
    public class UdonSyncedAttribute : System.Attribute { public UdonSyncedAttribute(){} public UdonSyncedAttribute(UdonSyncMode m){} }
    public enum UdonSyncMode { None, Linear, Smooth }
    public class FieldChangeCallbackAttribute : System.Attribute { public FieldChangeCallbackAttribute(string s){} }
    public class UdonSharpBehaviour : MonoBehaviour { public string InteractionText; public bool DisableInteractive; public void RequestSerialization(){} public void SendCustomEvent(string e){} public void SendCustomEventDelayedSeconds(string e,float s){} public void SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget t,string e){} public virtual void Interact(){} public virtual void OnDeserialization(){} public virtual void OnPlayerJoined(VRCPlayerApi p){} public virtual void OnPlayerLeft(VRCPlayerApi p){} public virtual void OnStationEntered(VRCPlayerApi p){} public virtual void OnStationExited(VRCPlayerApi p){} public virtual void OnPlayerRestored(VRCPlayerApi p){} public virtual void OnPickup(){} public virtual void OnDrop(){} public virtual void OnPickupUseDown(){} public virtual void OnPlayerTriggerEnter(VRCPlayerApi p){} public virtual void OnPlayerTriggerExit(VRCPlayerApi p){} public virtual void InputJump(bool v, VRC.Udon.Common.UdonInputEventArgs a){} public virtual void OnOwnershipTransferred(VRCPlayerApi p){} public virtual void OnPostSerialization(VRC.Udon.Common.SerializationResult r){} public virtual bool OnOwnershipRequest(VRCPlayerApi a, VRCPlayerApi b)=>true; public void SetProgramVariable(string n,object v){} public object GetProgramVariable(string n)=>null; }
    public class UdonSharpProgramAsset : VRC.Udon.Common.Interfaces.AbstractUdonProgramSource { public UnityEditor.MonoScript sourceCsScript; public System.Type GetClass()=>null; public void CompileCsProgram(){} public static void CompileAllCsPrograms(bool a=false,bool b=false){} }
}
namespace VRC.Udon.Common { public struct UdonInputEventArgs { public bool boolValue; public float floatValue; } }
namespace UdonSharpEditor { public static class UdonSharpEditorUtility { public static VRC.Udon.UdonBehaviour GetBackingUdonBehaviour(UdonSharp.UdonSharpBehaviour b)=>null; public static void CopyProxyToUdon(UdonSharp.UdonSharpBehaviour b){} public static VRC.Udon.UdonBehaviour ConvertToUdonBehaviours(UdonSharp.UdonSharpBehaviour b)=>null; public static void RunBehaviourSetup(UdonSharp.UdonSharpBehaviour b){} } }
