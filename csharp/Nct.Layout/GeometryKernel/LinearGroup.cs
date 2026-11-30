namespace Nct.Layout;

public sealed record LinearEquation(IReadOnlyDictionary<string,double> Terms,double Constant,bool Hard=true,double Priority=0);
public sealed record LinearResult(bool Ok,string? Code,string? Error,IReadOnlyDictionary<string,double>? Values,bool Underconstrained,IReadOnlyList<int> RejectedSoft);

public static class LinearGroup
{
    private sealed record RowResult(bool Ok,double[] Values,int Rank);
    private static RowResult SolveRows(IEnumerable<double[]> rows,int count)
    {
        var matrix=rows.Select(r=>(double[])r.Clone()).ToArray();var pivots=new List<int>();const double eps=1e-9;var p=0;
        for(var col=0;col<count&&p<matrix.Length;col++){var best=p;for(var r=p+1;r<matrix.Length;r++)if(Math.Abs(matrix[r][col])>Math.Abs(matrix[best][col]))best=r;
            if(Math.Abs(matrix[best][col])<eps)continue;(matrix[p],matrix[best])=(matrix[best],matrix[p]);var scale=matrix[p][col];for(var j=col;j<=count;j++)matrix[p][j]/=scale;
            for(var r=0;r<matrix.Length;r++)if(r!=p){var factor=matrix[r][col];for(var j=col;j<=count;j++)matrix[r][j]-=factor*matrix[p][j];}pivots.Add(col);p++;}
        for(var r=p;r<matrix.Length;r++)if(matrix[r].Take(count).All(v=>Math.Abs(v)<eps)&&Math.Abs(matrix[r][count])>=eps)return new(false,[],pivots.Count);
        var values=new double[count];for(var i=0;i<pivots.Count;i++)values[pivots[i]]=matrix[i][count];return new(true,values,pivots.Count);
    }
    public static LinearResult Solve(IReadOnlyDictionary<string,double> variables,IReadOnlyList<LinearEquation> equations)
    {
        LinearResult Fail(string code,string error)=>new(false,code,error,null,false,[]);
        var names=variables.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(names.Any(n=>!double.IsFinite(variables[n])))return Fail("invalid_input","Invalid initial value");
        var rows=new List<double[]>();var soft=new List<(double[] Row,double Priority,int Index)>();
        for(var i=0;i<equations.Count;i++){var equation=equations[i];if(equation.Terms is null||!double.IsFinite(equation.Constant)||!double.IsFinite(equation.Priority))return Fail("invalid_input",$"Invalid equation {i}");var row=new double[names.Length+1];
            foreach(var term in equation.Terms){var index=Array.IndexOf(names,term.Key);if(index<0||!double.IsFinite(term.Value))return Fail("invalid_input",$"Unknown variable or invalid coefficient: {term.Key}");row[index]=term.Value;}row[names.Length]=equation.Constant;if(equation.Hard)rows.Add(row);else soft.Add((row,equation.Priority,i));}
        if(!SolveRows(rows,names.Length).Ok)return Fail("infeasible","Inconsistent hard equations");
        var rejected=new List<int>();foreach(var entry in soft.OrderByDescending(s=>s.Priority).ThenBy(s=>s.Index)){if(SolveRows(rows.Append(entry.Row),names.Length).Ok)rows.Add(entry.Row);else rejected.Add(entry.Index);}
        var rank=SolveRows(rows,names.Length).Rank;for(var i=0;i<names.Length;i++){var row=new double[names.Length+1];row[i]=1;row[names.Length]=variables[names[i]];if(SolveRows(rows.Append(row),names.Length).Ok)rows.Add(row);}
        var solved=SolveRows(rows,names.Length);var result=new Dictionary<string,double>(StringComparer.Ordinal);for(var i=0;i<names.Length;i++)result[names[i]]=solved.Values[i];return new(true,null,null,result,rank<names.Length,rejected);
    }
}
