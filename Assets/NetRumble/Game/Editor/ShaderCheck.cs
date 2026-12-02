// Compiles NetRumble's two shaders for Direct3D in the Editor, with no player build, and writes what the compiler said.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace NetRumble.Game.Editor
{
    /// <summary>
    /// EDITOR ONLY. Compiles NetRumble's two shaders, <c>NetRumble/Sprite</c>
    /// and <c>NetRumble/LitBody</c>, for Direct3D, with no player build,
    /// and writes what the compiler said to <c>Logs/shader-check.txt</c> in the project.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Run it in batch mode, as the release build method runs:
    /// <c>Unity.exe -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod
    /// NetRumble.Game.Editor.ShaderCheck.Run -logFile &lt;log file&gt;</c>. The Editor exits with 0 when each variant
    /// compiles with no error and no warning, and with 1 otherwise.
    /// </para>
    /// <para>
    /// For each pass, the check compiles the vertex and the fragment stage of each variant: the plain one, and the
    /// instanced one when the shader declares instancing. It compiles for Direct3D and 64-bit Windows; Unity uses the
    /// same shader compiler for Direct3D 12. It also counts the messages that the Editor holds for each shader.
    /// </para>
    /// <para>
    /// The file holds the shader names, the variant counts, the error and warning counts and the first line of each
    /// message, with no path. The check saves no asset and opens no scene.
    /// </para>
    /// </remarks>
    public static class ShaderCheck
    {
        /// <summary>The file that the check writes, in the project's <c>Logs</c> folder.</summary>
        public const string ResultFileName = "shader-check.txt";

        private const string LogPrefix = "[ShaderCheck] ";
        private const string InstancingKeyword = "INSTANCING_ON";
        private const string InstancingPragma = "multi_compile_instancing";

        private static readonly string[] ShaderPaths =
        {
            "Assets/NetRumble/Game/Resources/NetRumble/Shaders/NetRumbleSprite.shader",
            "Assets/NetRumble/Game/Resources/NetRumble/Shaders/NetRumbleLitBody.shader",
        };

        private static readonly ShaderType[] Stages = { ShaderType.Vertex, ShaderType.Fragment };

        /// <summary>The batch entry point. It exits the Editor with 0 on a pass and with 1 on a failure.</summary>
        public static void Run()
        {
            var passed = false;

            try
            {
                passed = Check();
            }
            catch (Exception failure)
            {
                // Whatever stops the check, the batch run must end with a failing exit code.
                Debug.LogException(failure);
            }

            EditorApplication.Exit(passed ? 0 : 1);
        }

        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath) ?? string.Empty;

        private static bool Check()
        {
            var report = new List<string>
            {
                "NetRumble shader check",
                "unity=" + Application.unityVersion,
                "platform=" + ShaderCompilerPlatform.D3D + " target=" + BuildTarget.StandaloneWindows64,
            };
            var passed = true;

            foreach (var path in ShaderPaths)
            {
                var result = CheckShader(path);
                result.AddTo(report);
                passed &= result.Passed;
            }

            report.Add("result=" + (passed ? "PASS" : "FAIL"));
            Write(report);
            return passed;
        }

        private static ShaderResult CheckShader(string path)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);

            if (shader == null)
            {
                return ShaderResult.Missing(Path.GetFileNameWithoutExtension(path));
            }

            var declaresInstancing = File.ReadAllText(Path.Combine(ProjectRoot, path)).Contains(InstancingPragma);
            var keywordSets = declaresInstancing
                ? new[] { Array.Empty<string>(), new[] { InstancingKeyword } }
                : new[] { Array.Empty<string>() };
            var result = new ShaderResult(shader.name, keywordSets.Length);
            var data = ShaderUtil.GetShaderData(shader);

            for (var subshaderIndex = 0; subshaderIndex < data.SubshaderCount; subshaderIndex++)
            {
                var subshader = data.GetSubshader(subshaderIndex);

                for (var passIndex = 0; passIndex < subshader.PassCount; passIndex++)
                {
                    CompilePass(subshader.GetPass(passIndex), keywordSets, result);
                }
            }

            foreach (var message in ShaderUtil.GetShaderMessages(shader))
            {
                result.AddEditorMessage(message);
            }

            result.Finish(ShaderUtil.ShaderHasError(shader), shader.isSupported);
            return result;
        }

        private static void CompilePass(ShaderData.Pass pass, string[][] keywordSets, ShaderResult result)
        {
            foreach (var keywords in keywordSets)
            {
                var variant = keywords.Length == 0 ? "plain" : "instanced";

                foreach (var stage in Stages)
                {
                    if (pass.HasShaderStage(stage))
                    {
                        result.AddCompile(
                            variant,
                            stage,
                            pass.CompileVariant(
                                stage,
                                keywords,
                                ShaderCompilerPlatform.D3D,
                                BuildTarget.StandaloneWindows64));
                    }
                }
            }
        }

        private static void Write(List<string> report)
        {
            var folder = Path.Combine(ProjectRoot, "Logs");
            Directory.CreateDirectory(folder);
            File.WriteAllText(
                Path.Combine(folder, ResultFileName),
                string.Join("\n", report) + "\n",
                new UTF8Encoding(false));

            foreach (var line in report)
            {
                Debug.Log(LogPrefix + line);
            }
        }

        /// <summary>What the compiler and the Editor said about one shader.</summary>
        private sealed class ShaderResult
        {
            // A path in a message, such as a drive letter and folders, which the file never holds.
            private static readonly Regex PathPattern = new Regex(@"[A-Za-z]:[\\/][^\s'""]*");

            private readonly string _name;
            private readonly int _variants;
            private readonly List<string> _messages = new List<string>();
            private bool _missing;
            private int _compiles;
            private int _failures;
            private int _errors;
            private int _warnings;
            private int _editorErrors;
            private int _editorWarnings;
            private bool _hasError;
            private bool _supported;

            public ShaderResult(string name, int variants)
            {
                _name = name;
                _variants = variants;
            }

            /// <summary>Whether each variant compiled, with no error and no warning anywhere.</summary>
            public bool Passed => !_missing && _compiles > 0 && _failures == 0 && _errors == 0 && _warnings == 0
                && _editorErrors == 0 && _editorWarnings == 0 && !_hasError;

            public static ShaderResult Missing(string fileName) => new ShaderResult(fileName, 0) { _missing = true };

            public void AddCompile(string variant, ShaderType stage, ShaderData.VariantCompileInfo info)
            {
                _compiles++;

                if (!info.Success)
                {
                    _failures++;
                }

                foreach (var message in info.Messages)
                {
                    if (message.severity == ShaderCompilerMessageSeverity.Error)
                    {
                        _errors++;
                    }
                    else
                    {
                        _warnings++;
                    }

                    _messages.Add(
                        $"message shader={_name} variant={variant} stage={stage} severity={message.severity}: {FirstLine(message.message)}");
                }
            }

            public void AddEditorMessage(ShaderMessage message)
            {
                if (message.severity == ShaderCompilerMessageSeverity.Error)
                {
                    _editorErrors++;
                }
                else
                {
                    _editorWarnings++;
                }

                _messages.Add(
                    $"message shader={_name} source=editor severity={message.severity}: {FirstLine(message.message)}");
            }

            public void Finish(bool hasError, bool supported)
            {
                _hasError = hasError;
                _supported = supported;
            }

            public void AddTo(List<string> report)
            {
                if (_missing)
                {
                    report.Add($"shader={_name} missing");
                    return;
                }

                report.Add(
                    $"shader={_name} variants={_variants} compiles={_compiles} failed={_failures} errors={_errors} " +
                    $"warnings={_warnings} editorErrors={_editorErrors} editorWarnings={_editorWarnings} " +
                    $"hasError={_hasError} supported={_supported}");
                report.AddRange(_messages);
            }

            /// <summary>The first line of a message, with each path taken out.</summary>
            private static string FirstLine(string? message)
            {
                var text = message ?? string.Empty;
                var end = text.IndexOfAny(new[] { '\r', '\n' });
                var first = end < 0 ? text : text.Substring(0, end);
                return PathPattern.Replace(first, "<path>").Trim();
            }
        }
    }
}
