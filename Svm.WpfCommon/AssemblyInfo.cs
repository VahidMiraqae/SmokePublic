using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;

// In SDK-style projects such as this one, several assembly attributes that were historically
// defined in this file are now automatically added during build and populated with
// values defined in project properties. For details of which attributes are included
// and how to customise this process see: https://aka.ms/assembly-info-properties


// Setting ComVisible to false makes the types in this assembly not visible to COM
// components.  If you need to access a type in this assembly from COM, set the ComVisible
// attribute to true on that type.

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,            // Where theme-specific resources are kept
    ResourceDictionaryLocation.SourceAssembly   // Where generic resources are kept
)]

[assembly: ComVisible(false)]

// The following GUID is for the ID of the typelib if this project is exposed to COM.

[assembly: Guid("db160704-2c6d-4bd5-80fd-6a1e02f41d55")]

[assembly: XmlnsDefinition("http://miraqae.ir/ns/svm.common", "Svm.WpfCommon.ViewModelBase")]
[assembly: XmlnsDefinition("http://miraqae.ir/ns/svm.common", "Svm.WpfCommon.CustomElements")]
[assembly: XmlnsDefinition("http://miraqae.ir/ns/svm.common", "Svm.WpfCommon.Attached")]
[assembly: XmlnsDefinition("http://miraqae.ir/ns/svm.common", "Svm.WpfCommon")]