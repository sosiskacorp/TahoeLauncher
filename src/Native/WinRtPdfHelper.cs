using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace MacOSTahoe
{
    /// <summary>
    /// Pure .NET Framework 4.x WinRT reflection wrapper over Windows.Data.Pdf.PdfDocument.
    /// Zero WinMD or external NuGet dependencies.
    /// </summary>
    public sealed class WinRtPdfHelper : IDisposable
    {
        private static readonly object _metaLock = new object();
        private static bool _metaAttempted = false;
        private static bool _metaAvailable = false;

        private static Type _pdfDocType;
        private static MethodInfo _loadFromFileAsyncMethod;
        private static PropertyInfo _pageCountProp;
        private static PropertyInfo _isPasswordProtectedProp;
        private static MethodInfo _getPageMethod;

        private static Type _pdfPageType;
        private static MethodInfo _renderToStreamAsyncWithOpts;
        private static MethodInfo _renderToStreamAsyncSimple;

        private static Type _renderOptionsType;
        private static PropertyInfo _destWidthProp;

        private static Type _storageFileType;
        private static MethodInfo _getFileFromPathAsyncMethod;

        private static Type _inMemStreamType;
        private static MethodInfo _streamSeekMethod;

        private static MethodInfo _asTaskGenericDef;
        private static MethodInfo _asTaskActionMethod;
        private static MethodInfo _asStreamForReadMethod;

        private object _pdfDoc;
        private int _pageCount;
        private bool _isPasswordProtected;

        public int PageCount
        {
            get { return _pageCount; }
        }

        public bool IsPasswordProtected
        {
            get { return _isPasswordProtected; }
        }

        public static bool IsAvailable()
        {
            EnsureMetadataResolved();
            return _metaAvailable;
        }

        private static void EnsureMetadataResolved()
        {
            if (_metaAttempted) return;
            lock (_metaLock)
            {
                if (_metaAttempted) return;
                _metaAttempted = true;
                try
                {
                    Assembly rtAsm = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                    if (rtAsm == null) return;

                    Type winRtSysExt = rtAsm.GetType("System.WindowsRuntimeSystemExtensions");
                    Type winRtStreamExt = rtAsm.GetType("System.IO.WindowsRuntimeStreamExtensions");
                    if (winRtSysExt == null || winRtStreamExt == null) return;

                    MethodInfo[] sysMethods = winRtSysExt.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < sysMethods.Length; i++)
                    {
                        MethodInfo m = sysMethods[i];
                        if (m.Name != "AsTask") continue;
                        ParameterInfo[] ps = m.GetParameters();
                        if (ps.Length != 1) continue;
                        if (m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 &&
                            ps[0].ParameterType.Name.StartsWith("IAsyncOperation", StringComparison.Ordinal))
                        {
                            _asTaskGenericDef = m;
                        }
                        else if (!m.IsGenericMethodDefinition && ps[0].ParameterType.Name == "IAsyncAction")
                        {
                            _asTaskActionMethod = m;
                        }
                    }

                    MethodInfo[] stMethods = winRtStreamExt.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < stMethods.Length; i++)
                    {
                        MethodInfo m = stMethods[i];
                        if (m.Name == "AsStreamForRead" && m.GetParameters().Length == 1)
                        {
                            _asStreamForReadMethod = m;
                            break;
                        }
                    }

                    _pdfDocType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime");
                    _pdfPageType = Type.GetType("Windows.Data.Pdf.PdfPage, Windows.Data.Pdf, ContentType=WindowsRuntime");
                    _renderOptionsType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime");
                    _storageFileType = Type.GetType("Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime");
                    _inMemStreamType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime");

                    if (_pdfDocType == null || _pdfPageType == null || _storageFileType == null ||
                        _inMemStreamType == null || _asTaskGenericDef == null || _asTaskActionMethod == null ||
                        _asStreamForReadMethod == null)
                    {
                        return;
                    }

                    _getFileFromPathAsyncMethod = _storageFileType.GetMethod("GetFileFromPathAsync", new Type[] { typeof(string) });
                    _loadFromFileAsyncMethod = null;
                    MethodInfo[] docMethods = _pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < docMethods.Length; i++)
                    {
                        if (docMethods[i].Name == "LoadFromFileAsync" && docMethods[i].GetParameters().Length == 1)
                        {
                            _loadFromFileAsyncMethod = docMethods[i];
                            break;
                        }
                    }
                    _pageCountProp = _pdfDocType.GetProperty("PageCount");
                    _isPasswordProtectedProp = _pdfDocType.GetProperty("IsPasswordProtected");
                    _getPageMethod = _pdfDocType.GetMethod("GetPage", new Type[] { typeof(uint) });

                    MethodInfo[] pageMethods = _pdfPageType.GetMethods(BindingFlags.Public | BindingFlags.Instance);
                    for (int i = 0; i < pageMethods.Length; i++)
                    {
                        if (pageMethods[i].Name != "RenderToStreamAsync") continue;
                        ParameterInfo[] ps = pageMethods[i].GetParameters();
                        if (ps.Length == 1) _renderToStreamAsyncSimple = pageMethods[i];
                        else if (ps.Length == 2) _renderToStreamAsyncWithOpts = pageMethods[i];
                    }

                    if (_renderOptionsType != null)
                    {
                        _destWidthProp = _renderOptionsType.GetProperty("DestinationWidth");
                    }

                    _streamSeekMethod = _inMemStreamType.GetMethod("Seek", new Type[] { typeof(ulong) });

                    _metaAvailable = (_getFileFromPathAsyncMethod != null &&
                                      _loadFromFileAsyncMethod != null &&
                                      _pageCountProp != null &&
                                      _getPageMethod != null &&
                                      (_renderToStreamAsyncSimple != null || _renderToStreamAsyncWithOpts != null) &&
                                      _streamSeekMethod != null);
                }
                catch
                {
                    _metaAvailable = false;
                }
            }
        }

        public static WinRtPdfHelper LoadFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            EnsureMetadataResolved();
            if (!_metaAvailable) return null;

            try
            {
                object fileOp = _getFileFromPathAsyncMethod.Invoke(null, new object[] { path });
                object storageFile = AwaitGeneric(fileOp, _storageFileType, 8000);
                if (storageFile == null) return null;

                object docOp = _loadFromFileAsyncMethod.Invoke(null, new object[] { storageFile });
                object pdfDoc = AwaitGeneric(docOp, _pdfDocType, 10000);
                if (pdfDoc == null) return null;

                WinRtPdfHelper wrapper = new WinRtPdfHelper();
                wrapper._pdfDoc = pdfDoc;
                object cntObj = _pageCountProp.GetValue(pdfDoc, null);
                wrapper._pageCount = cntObj != null ? Convert.ToInt32(cntObj) : 0;
                if (_isPasswordProtectedProp != null)
                {
                    object pwObj = _isPasswordProtectedProp.GetValue(pdfDoc, null);
                    wrapper._isPasswordProtected = pwObj is bool && (bool)pwObj;
                }
                return wrapper;
            }
            catch
            {
                return null;
            }
        }

        public BitmapImage RenderPageBitmap(int pageIndex, uint maxWidth)
        {
            if (_pdfDoc == null || pageIndex < 0 || pageIndex >= _pageCount) return null;
            object page = null;
            object memStream = null;
            try
            {
                page = _getPageMethod.Invoke(_pdfDoc, new object[] { (uint)pageIndex });
                if (page == null) return null;

                memStream = Activator.CreateInstance(_inMemStreamType);
                if (memStream == null) return null;

                object action;
                if (_renderToStreamAsyncWithOpts != null && _renderOptionsType != null && _destWidthProp != null && maxWidth > 0)
                {
                    object opts = Activator.CreateInstance(_renderOptionsType);
                    _destWidthProp.SetValue(opts, maxWidth, null);
                    action = _renderToStreamAsyncWithOpts.Invoke(page, new object[] { memStream, opts });
                }
                else
                {
                    action = _renderToStreamAsyncSimple.Invoke(page, new object[] { memStream });
                }

                if (!AwaitAction(action, 10000)) return null;

                _streamSeekMethod.Invoke(memStream, new object[] { 0UL });
                Stream netStream = _asStreamForReadMethod.Invoke(null, new object[] { memStream }) as Stream;
                if (netStream == null) return null;

                using (netStream)
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int read;
                    while ((read = netStream.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, read);
                    }
                    if (ms.Length == 0) return null;
                    ms.Position = 0;

                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                IDisposable dispPage = page as IDisposable;
                if (dispPage != null) { try { dispPage.Dispose(); } catch { } }
                IDisposable dispStream = memStream as IDisposable;
                if (dispStream != null) { try { dispStream.Dispose(); } catch { } }
            }
        }

        private static object AwaitGeneric(object asyncOp, Type resultType, int timeoutMs)
        {
            if (asyncOp == null) return null;
            MethodInfo asTask = _asTaskGenericDef.MakeGenericMethod(resultType);
            Task task = asTask.Invoke(null, new object[] { asyncOp }) as Task;
            if (task == null) return null;
            if (!task.Wait(timeoutMs)) return null;
            PropertyInfo resProp = task.GetType().GetProperty("Result");
            return resProp != null ? resProp.GetValue(task, null) : null;
        }

        private static bool AwaitAction(object asyncAction, int timeoutMs)
        {
            if (asyncAction == null) return false;
            Task task = _asTaskActionMethod.Invoke(null, new object[] { asyncAction }) as Task;
            if (task == null) return false;
            return task.Wait(timeoutMs);
        }

        public void Dispose()
        {
            IDisposable disp = _pdfDoc as IDisposable;
            _pdfDoc = null;
            _pageCount = 0;
            if (disp != null)
            {
                try { disp.Dispose(); } catch { }
            }
        }
    }
}
