using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using WeiGuiJiLuQuChong.Model.FCDB_HF;

namespace WeiGuiJiLuQuChong
{
    public class DAL
    {
        public List<T> GetDataList<T>(string sql,string connStr)
        {
            using (FCDB_HFEntities db =new FCDB_HFEntities(connStr))
                return db.Database.SqlQuery<T>(sql).ToList();
        }
    }
}
