
using System.ComponentModel;
using Bibliotec_MVC___manha.Data;
using Bibliotec_MVC___manha.Models;
using Bibliotec_MVC___manha.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore.Storage;

namespace Bibliotec_MVC___manha.Controllers;

[Authorize(Roles = "Administrador")]
public class UsuarioController : Controller
{
    private readonly AppDbContext _context;

    // Permite acessar as informações do ambiente da aplicação, como o caminho da pasta wwwroot.
    private readonly IWebHostEnvironment _environment;
    private readonly IPasswordHasher<Usuario> _passwordHasher;

    public UsuarioController(
        AppDbContext context,
        IWebHostEnvironment environment,
        IPasswordHasher<Usuario> passwordHasher)
    {
        _context = context;
        _environment = environment;
        _passwordHasher = passwordHasher;
    }

    // Carrega os cursos cadastrados no banco de dados.
    // O ViewBag utiliza tipagem dinâmica, permitindo criar e acessar as propriedades sem precisar realizar uma conversão explícita de tipo.
    private async Task CarregarCursos()
    {
        ViewBag.Cursos = await _context.Curso
            .OrderBy(c => c.Nome)
            .ToListAsync();
    }

    [HttpGet]
    public async Task<IActionResult> Cadastrar()
    {
        // carrega os cursos cadastrados
        await CarregarCursos();

        // retorna a view com uma view model vazia
        // por boas práticas, é legal retornar a view model para garantir que o model seja inicializado.
        return View(new CadastrarUsuarioViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Cadastrar(CadastrarUsuarioViewModel model)
    {
        if (model.TipoUsuario != "Aluno" && model.TipoUsuario != "Administrador")
        {
            ModelState.AddModelError("TipoUsuario", "Tipo de usuário inválido.");
        }

        bool emailExiste = await _context.Usuario.AnyAsync(u => u.Email == model.Email);

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
        }

        // valida campos específicos de aluno
        if (model.TipoUsuario == "Aluno")
        {
            // valida se o campo está vazio ou se possui espaço em branco
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula.");
            }
            else
            {
                bool matriculaExiste = await _context.Aluno.AnyAsync(a => a.Matricula == model.Matricula);

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada");
                }
            }

            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Informe a data de nascimento");
            }
            // valida se a data cadastrada é maior que a data atual
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Today))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido.");
            }
        }

        // Valida os campos específicos do administrador
        if (model.TipoUsuario == "Administrador")
        {
            if (string.IsNullOrWhiteSpace(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF.");
            }
            else
            {
                bool nifExiste = await _context.Administrador.AnyAsync(a => a.NIF == model.NIF);

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado.");
                }
            }
        }

        // verifica a extensão da imagem
        if (model.Foto != null)
        {
            // obtém a extensão do arquivo e converte para letras minúsculas.
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            // Verifica se a extensão do arquivo está entre as permitidas
            // Contains(extensao) -> verifica se determinado valor está dentro do array, retorna true ou false.
            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido");
            }
        }

        // Verifica se existem erros de validação
        if (!ModelState.IsValid)
        {
            // temos que carregar os cursos novamente, pois o viewbag não mantém os dados entre as requisições
            // para preencher o select novamente, precisamos chamar CarregarCursos(); novamente
            await CarregarCursos();
            return View(model);
        }

        // Cria um novo usuário
        Usuario usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            DataCadastro = DateTime.Now,
            Excluido = false
        };

        // gera o hash da senha
        usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);

        // verifica se uma foto foi enviada
        if (model.Foto != null)
        {
            // Define a pasta onde as fotos serão armazenadas
            // _environment.WebRootPath: retorna o caminho físico da pasta wwwroot
            // Path.Combine(): combina as partes do caminho, utilizando os separadores adequados do sistema operacional.
            // "imgs", "usuarios" -> são as subpastas onde as imagens serão armazenadas.
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");

            // Cria a pasta caso ela não exista
            Directory.CreateDirectory(pasta);

            // Obtém a extensão da imagem (que já validamos antes)
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            // gera um nome único para a imagem
            var nomeArquivo = Guid.NewGuid().ToString() + extensao;

            // Monta o caminho completo do arquivo
            var caminho = Path.Combine(pasta, nomeArquivo);

            // Salva a imagem
            // FileStream: classe utilizada para realizar operações de leitura e escrita em arquivos
            // FileMode.Create: cria um novo arquivo ou sobrescreve um arquivo existente
            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                // CopyToAsync(stream): copia o conteúdo da foto (que o usuário enviou: model.Foto) enviada para o arquivo
                await model.Foto.CopyToAsync(stream);
            }

            // Define o caminho da foto no banco de dados
            usuario.CaminhoFoto = "/imgs/usuarios/" + nomeArquivo;
        }

        // Adiciona o usuário ao contexto
        _context.Usuario.Add(usuario);

        // Cria o registro específico do aluno
        if (model.TipoUsuario == "Aluno")
        {
            Aluno aluno = new Aluno
            {
                IdAlunoNavigation = usuario,
                Matricula = model.Matricula!,
                Celular = model.Celular,
                DataNascimento = model.DataNascimento!.Value,
                IdCurso = model.IdCurso!.Value,
                EmailVerificado = false
            };

            _context.Aluno.Add(aluno);
        }

        // Cria o registro específico do adm
        if (model.TipoUsuario == "Administrador")
        {
            Administrador administrador = new Administrador
            {
                IdAdministradorNavigation = usuario,
                NIF = model.NIF!,
                NivelAcesso = 1
            };

            _context.Administrador.Add(administrador);
        }

        // Salva o usuário e seu respectivo perfil (adm ou aluno)
        await _context.SaveChangesAsync();

        // armazena uma mensagem temporária de sucesso
        // podemos estilizar depois
        TempData["Sucesso"] = "Usuário cadastrado com sucesso";

        return RedirectToAction("Index");

    }

    [HttpGet]
    public async Task<IActionResult> Index(string? busca, int? idCurso, string? tipoUsuario, bool? excluido)
    {
        // Cria a consula dos usuários e seus relacionamentos (JOIN)
        var consulta = _context.Usuario
        // Carrega os dados do curso associado ao alino
        // Include: carrega um relacionamento direto da entidade principal (Usuario)
        .Include(u => u.Aluno)
        // ThenInclude: Carrega um relacionamento da entidade incluída anteriormente (Aluno)
        .ThenInclude(a => a!.IdCursoNavigation)
        .Include(u => u.Administrador)
        // AsQueryable(); Permite construir a consulta antes de executá-la
        // Possibilita adicionar filtros, odernações e outras condições ates da busca no banco de dados.
        .AsQueryable();

        // se existir alguma coisa na busca, vai procurar por email, nome ou curso
        if (!string.IsNullOrWhiteSpace(busca))
        {
            consulta = consulta.Where(u =>
            u.Nome.Contains(busca) ||
            u.Email.Contains(busca) ||
            (u.Aluno != null &&
            u.Aluno.IdCursoNavigation.Nome.Contains(busca))
            );
        }
        // Filtra pelo curso selecionado
        if (idCurso.HasValue)
        {
            consulta = consulta.Where(u =>
            u.Aluno != null &&
            u.Aluno.IdAluno == idCurso.Value);
        }

        // Filtra pelo tipo de usuário
        if (tipoUsuario == "aluno")
        {
            consulta = consulta.Where(u => u.Aluno != null);
        }
        else if (tipoUsuario == "Administrador")
        {
            consulta = consulta.Where(u => u.Administrador != null);
        }
        if (excluido.HasValue)
        {
            consulta = consulta.Where(u => u.Excluido == excluido.Value);
        }
        // Carrega os cursos disponíveis para o filtro
        await CarregarCursos();

        // Mantém os valores preenchidos nos campos de busca e filtros
        ViewBag.Busca = busca;
        ViewBag.IdCurso = idCurso;
        ViewBag.TipoUsuario = tipoUsuario;
        ViewBag.Excluido = excluido;

        // Executa a consulta e ordena os usuários pelo nome
        var usuarios = await consulta
        .OrderBy(u => u.Nome)
        .ToListAsync();

        // Retorna a visualização da index(listagem de usuários), com os usuários encontrados (com filro ou não).
        return View(usuarios);
    }
}