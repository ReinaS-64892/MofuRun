using System;
using System.IO;
using System.Linq;
using nadena.dev.ndmf;
using UnityEngine;

namespace MofuRun;

// ErrorReport logs the text before adding context and severity. In a CLI
// build, render its records once, after the enclosing step has completed.
internal sealed class BuildDiagnostics : IDisposable
{
    [ThreadStatic] static ErrorReport active;
    readonly ErrorReport previous=active;
    readonly ErrorReport report;
    int position;
    internal BuildDiagnostics(ErrorReport report)
    {
        active=this.report=report;
    }

    internal static bool Deferred(LogType type,string message)=>active!=null &&
        active==ErrorReport.CurrentReport && type==LogType.Warning &&
        message.StartsWith("[NDMF] Error Reported: ",StringComparison.Ordinal);

    public void Dispose()=>active=previous;

    internal void Check()
    {
        var records=report.Errors;
        if(position==records.Count)return;
        while(position<records.Count)
        {
            var record=records[position++];
            if(record.TheError.Severity<ErrorSeverity.Error)
                Console.Error.WriteLine(Format(record));
        }
        if(records.Any(e=>e.TheError.Severity>=ErrorSeverity.Error))
            throw new InvalidDataException(string.Join(Environment.NewLine,records
                .Where(e=>e.TheError.Severity>=ErrorSeverity.Error).Select(Format)));
    }

    static string Format(ErrorContext record)
    {
        var error=record.TheError;
        var pass=record.PassName ?? record.ExtensionContext?.Name ?? record.Plugin?.QualifiedName ?? "NDMF";
        var prefix=$"[{error.Severity}] [{pass}]";
        if(error is SimpleError detail)
        {
            prefix+=$" [{detail.TitleKey}]";
            var paths=detail.References.Select(r=>r.Path).Where(p=>!string.IsNullOrEmpty(p)).Distinct();
            var targets=string.Join(", ",paths);
            if(targets!="")prefix+=$" ({targets})";
        }
        return prefix+" "+error.ToMessage();
    }
}
