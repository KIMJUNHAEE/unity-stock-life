// API surface needed to run the unmodified simulation outside the Unity editor.
using System;

namespace UnityEngine
{
    public class Object { }
    public class ScriptableObject : Object { }
    public class Sprite : Object { }
    public class AudioClip : Object { }
    public class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
    public class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    public class TextAreaAttribute : Attribute { public TextAreaAttribute() { } public TextAreaAttribute(int a, int b) { } }
    public static class Resources
    {
        public static Object Config;
        public static T Load<T>(string name) where T : Object => Config as T;
    }
    public static class Application
    {
        public static string persistentDataPath = ".";
        public static string dataPath = ".";
        public static string streamingAssetsPath = "";
    }
    public static class Time { public static float realtimeSinceStartup => 0; }
    public static class Debug { public static void LogError(object value) => Console.Error.WriteLine(value); public static void LogWarning(object value) => Console.Error.WriteLine(value); }
    public static class Mathf
    {
        public static int Clamp(int value, int min, int max) => Math.Clamp(value,min,max);
        public static bool Approximately(float a,float b) => Math.Abs(a-b)<0.000001f;
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero => new(0,0);
        public static Vector2 one => new(1,1);
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float width,float height) { this.x=x;this.y=y;this.width=width;this.height=height; }
    }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1) { this.r=r;this.g=g;this.b=b;this.a=a; }
        public static Color white => new(1,1,1);
    }
    public static class ColorUtility
    {
        static string Hex(float value) => ((int)Math.Round(Math.Clamp(value,0,1)*255)).ToString("X2");
        public static string ToHtmlStringRGB(Color color) => Hex(color.r)+Hex(color.g)+Hex(color.b);
        public static string ToHtmlStringRGBA(Color color) => ToHtmlStringRGB(color)+Hex(color.a);
        public static bool TryParseHtmlString(string text,out Color color) { color=Color.white; return false; }
    }
}
